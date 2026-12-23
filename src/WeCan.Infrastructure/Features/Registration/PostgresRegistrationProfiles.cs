using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Registration;
using WeCan.Domain.Features.Registration;

namespace WeCan.Infrastructure.Features.Registration;

/// <summary>Reads and edits verified drafts without modifying accounts, expiry times or name holds.</summary>
internal sealed class PostgresRegistrationProfiles(
    [FromKeyedServices(DependencyInjection.RegistrationDatabase)] NpgsqlDataSource dataSource,
    TimeProvider clock) : IRegistrationProfiles
{
    private const string OwnedDraft = PostgresRegistrationTokens.LiveCredential + " AND p.id = @draft AND t.id = @token";

    private const string DetailsSaved =
        "p.full_name IS NOT NULL AND p.display_name IS NOT NULL AND p.date_of_birth IS NOT NULL";

    // Identity's unique index is uppercase. Holds use the lowercase handle and release at the exact boundary.
    private const string AvailableNames = """
        SELECT candidate FROM unnest(@names) WITH ORDINALITY AS names(candidate, position)
        WHERE NOT EXISTS (SELECT FROM wecan.users WHERE normalized_username = upper(candidate COLLATE "C"))
          AND NOT EXISTS (SELECT FROM wecan.username_holds WHERE username = candidate AND release_at > @now)
        ORDER BY position
        """;

    public async Task<DraftName?> ReadNameAsync(RegistrationAccess access, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT p.full_name " + OwnedDraft);
        BindAccess(command, access);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new DraftName(await reader.IsDBNullAsync(0, cancellationToken) ? null : reader.GetString(0))
            : null;
    }

    public async Task<UsernameOptions?> AvailableAsync(RegistrationAccess access,
        IReadOnlyList<Username> candidates, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            $"SELECT {DetailsSaved}, ARRAY({AvailableNames}) {OwnedDraft}");
        BindAccess(command, access);
        command.Add("names", NpgsqlDbType.Array | NpgsqlDbType.Text, candidates.Select(name => name.Value).ToArray());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new UsernameOptions(reader.GetBoolean(0), await reader.GetFieldValueAsync<string[]>(1, cancellationToken))
            : null;
    }

    public Task<ProfileResult> SaveDetailsAsync(RegistrationAccess access, PersonalDetails details,
        CancellationToken cancellationToken) =>
        WriteAsync(access, async (connection, transaction, _, token) =>
        {
            await using var command = new NpgsqlCommand("""
                UPDATE wecan.pending_registrations
                SET full_name = @full, display_name = @display, date_of_birth = @birth
                WHERE id = @draft RETURNING username IS NOT NULL
                """, connection, transaction);
            command.Add("draft", NpgsqlDbType.Uuid, access.DraftId);
            command.Add("full", NpgsqlDbType.Text, details.FullName);
            command.Add("display", NpgsqlDbType.Text, details.DisplayName);
            command.Add("birth", NpgsqlDbType.Date, details.DateOfBirth);
            return new ProfileResult.DetailsSaved((bool)(await command.ExecuteScalarAsync(token))!);
        }, cancellationToken);

    public Task<ProfileResult> EndIneligibleAttemptAsync(RegistrationAccess access, CancellationToken cancellationToken) =>
        WriteAsync(access, async (connection, transaction, _, token) =>
        {
            await using var command = new NpgsqlCommand(
                "UPDATE wecan.registration_tokens SET revoked_at = @now WHERE id = @token", connection, transaction);
            command.Add("token", NpgsqlDbType.Uuid, access.TokenId);
            command.Add("now", NpgsqlDbType.TimestampTz, clock.GetUtcNow());
            if (await command.ExecuteNonQueryAsync(token) != 1)
            {
                throw new InvalidOperationException("The locked credential was not updated.");
            }

            return new ProfileResult.AgeIneligible();
        }, cancellationToken);

    public Task<ProfileResult> SaveUsernameAsync(RegistrationAccess access, Username username,
        CancellationToken cancellationToken) =>
        WriteAsync(access, async (connection, transaction, detailsSaved, token) =>
        {
            if (!detailsSaved)
            {
                return new ProfileResult.StepRequired();
            }

            await using var command = new NpgsqlCommand($"""
                UPDATE wecan.pending_registrations SET username = @username
                WHERE id = @draft
                  AND EXISTS ({AvailableNames})
                """, connection, transaction);
            command.Add("draft", NpgsqlDbType.Uuid, access.DraftId);
            command.Add("username", NpgsqlDbType.Varchar, username.Value);
            command.Add("names", NpgsqlDbType.Array | NpgsqlDbType.Text, new[] { username.Value });
            command.Add("now", NpgsqlDbType.TimestampTz, clock.GetUtcNow());
            return await command.ExecuteNonQueryAsync(token) == 1
                ? new ProfileResult.UsernameSaved(username.Value) : new ProfileResult.UsernameUnavailable();
        }, cancellationToken);

    private void BindAccess(NpgsqlCommand command, RegistrationAccess access)
    {
        command.Add("draft", NpgsqlDbType.Uuid, access.DraftId);
        command.Add("token", NpgsqlDbType.Uuid, access.TokenId);
        command.Add("now", NpgsqlDbType.TimestampTz, clock.GetUtcNow());
    }

    // Lock both rows so re-verification and draft retirement cannot race a write. Check the clock again
    // after acquiring the locks because a request may have waited past either deadline.
    private async Task<ProfileResult> WriteAsync(RegistrationAccess access,
        Func<NpgsqlConnection, NpgsqlTransaction, bool, CancellationToken, Task<ProfileResult>> write,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        bool detailsSaved;
        await using (var command = new NpgsqlCommand(
            $"SELECT least(p.expires_at, t.expires_at), {DetailsSaved} {OwnedDraft} FOR UPDATE OF p, t",
            connection, transaction))
        {
            BindAccess(command, access);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)
                || await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken) <= clock.GetUtcNow())
            {
                return new ProfileResult.VerificationRequired();
            }

            detailsSaved = reader.GetBoolean(1);
        }

        var result = await write(connection, transaction, detailsSaved, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
