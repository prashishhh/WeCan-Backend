using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using OpenIddict.Abstractions;
using WeCan.Application.Features.Users.AppleNotifications;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Login.Sessions;
using WeCan.Infrastructure.Features.Login.SignInMethods;
using WeCan.Infrastructure.Features.Registration;
using WeCan.Infrastructure.Features.Users.AccountDeletion;

namespace WeCan.Infrastructure.Features.Users.AppleNotifications;

/// <summary>Applies Apple's notifications on the account deletion role.</summary>
/// <remarks>
/// Each change takes the account's device admission lock and sign-in methods lock, the locks that sign-in, linking and
/// deletion take, then checks the link again under them. A sign-in either finishes first, and its session is signed
/// out here, or starts after and finds no link or an account no longer active. Sessions end in the database before
/// the commit; the token server's authorizations are revoked after it.
/// </remarks>
internal sealed class PostgresAppleIdentityChanges(
    [FromKeyedServices(DependencyInjection.AccountDeletionDatabase)] NpgsqlDataSource dataSource,
    IOpenIddictAuthorizationManager authorizations) : IAppleIdentityChanges
{
    private const string AppleProvider = "Apple";

    public Task<AppleIdentityChange> RevokeConsentAsync(string subject, DateTimeOffset now,
        CancellationToken cancellationToken) => ApplyAsync(subject, now, removeAppleId: false, cancellationToken);

    public Task<AppleIdentityChange> RemoveAppleIdAsync(string subject, DateTimeOffset now,
        CancellationToken cancellationToken) => ApplyAsync(subject, now, removeAppleId: true, cancellationToken);

    private async Task<AppleIdentityChange> ApplyAsync(string subject, DateTimeOffset now, bool removeAppleId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        var at = RegistrationSql.Truncate(now);
        var ended = new List<Guid>();
        AppleIdentityChange change;
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        {
            // Apple has ended the token either way; a token kept for a sign-up that never finished goes too.
            await using (var forget = new NpgsqlCommand(
                             "DELETE FROM wecan.apple_refresh_tokens WHERE provider_key = @key", connection))
            {
                forget.Add("key", NpgsqlDbType.Text, subject);
                await forget.ExecuteNonQueryAsync(cancellationToken);
            }

            if (await FindLinkedAccountAsync(connection, null, subject, cancellationToken) is not { } userId)
            {
                return new AppleIdentityChange.NotLinked();
            }

            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await PostgresAccountDeletions.LockAsync(connection, transaction,
                PostgresDeviceSessions.AdmissionLockPrefix + userId.ToString("D"), cancellationToken);
            await PostgresAccountDeletions.LockAsync(connection, transaction,
                PostgresProviderLinks.AccountLock + userId.ToString("D"), cancellationToken);
            // The link may have been removed, or the account deleted, since it was found.
            if (await FindLinkedAccountAsync(connection, transaction, subject, cancellationToken) != userId
                || await LockAccountAsync(connection, transaction, userId, cancellationToken) is not { } account)
            {
                return new AppleIdentityChange.NotLinked();
            }

            ended.AddRange(await SignOutAsync(connection, transaction, userId, at, cancellationToken));
            if (!removeAppleId)
            {
                change = new AppleIdentityChange.SignedOut(userId);
                await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.AppleConsentRevoked, at,
                    cancellationToken, userId);
            }
            else if (await HasOtherSignInMethodAsync(connection, transaction, userId, cancellationToken))
            {
                await using (var unlink = new NpgsqlCommand("""
                    DELETE FROM wecan.user_logins
                    WHERE user_id = @user AND login_provider = @provider AND provider_key = @key
                    """, connection, transaction))
                {
                    unlink.Add("user", NpgsqlDbType.Uuid, userId);
                    unlink.Add("provider", NpgsqlDbType.Text, AppleProvider);
                    unlink.Add("key", NpgsqlDbType.Text, subject);
                    await unlink.ExecuteNonQueryAsync(cancellationToken);
                }

                change = new AppleIdentityChange.Unlinked(userId, account.Email);
                await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.AppleIdDeleted, at,
                    cancellationToken, userId);
            }
            else if (account.Status is AccountStatus.Active or AccountStatus.Deactivated)
            {
                // Without the Apple ID the account cannot be signed in to; it is deleted unless its holder resets the
                // password through its address and keeps it within the 30 days. The link stays until completion.
                var dueAt = AccountDeletionRules.DueAt(at);
                await using (var schedule = new NpgsqlCommand("""
                    UPDATE wecan.users
                    SET status = 4, deactivated_at = NULL, deletion_requested_at = @now, deletion_due_at = @due
                    WHERE id = @user;
                    UPDATE wecan.password_reset_tokens SET revoked_at = greatest(@now, issued_at)
                    WHERE user_id = @user AND revoked_at IS NULL;
                    """, connection, transaction))
                {
                    schedule.Add("user", NpgsqlDbType.Uuid, userId);
                    schedule.Add("now", NpgsqlDbType.TimestampTz, at);
                    schedule.Add("due", NpgsqlDbType.TimestampTz, dueAt);
                    await schedule.ExecuteNonQueryAsync(cancellationToken);
                }

                change = new AppleIdentityChange.DeletionScheduled(userId, account.Email, dueAt);
                await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.AppleIdDeleted, at,
                    cancellationToken, userId);
                await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.DeletionRequested, at,
                    cancellationToken, userId);
            }
            else
            {
                // Already pending deletion, or restricted: nothing more than the sign-out.
                change = new AppleIdentityChange.SignedOut(userId);
                await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.AppleIdDeleted, at,
                    cancellationToken, userId);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        // The sessions already fail every request; revoking their token server entries completes the sign-out.
        foreach (var authorizationId in ended)
        {
            if (await authorizations.FindByIdAsync(authorizationId.ToString("D"), CancellationToken.None)
                is { } authorization)
            {
                await authorizations.TryRevokeAsync(authorization, CancellationToken.None);
            }
        }

        return change;
    }

    private static async Task<Guid?> FindLinkedAccountAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, string subject, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT user_id FROM wecan.user_logins WHERE login_provider = @provider AND provider_key = @key
            """, connection, transaction);
        command.Add("provider", NpgsqlDbType.Text, AppleProvider);
        command.Add("key", NpgsqlDbType.Text, subject);
        return await command.ExecuteScalarAsync(cancellationToken) is Guid userId ? userId : null;
    }

    private sealed record LinkedAccount(AccountStatus Status, string? Email);

    private static async Task<LinkedAccount?> LockAccountAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT status, CASE WHEN email_confirmed THEN email END FROM wecan.users WHERE id = @user FOR UPDATE
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new LinkedAccount((AccountStatus)reader.GetInt16(0),
            await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1));
    }

    // A password, or a link to a provider other than Apple.
    private static async Task<bool> HasOtherSignInMethodAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT wecan.user_has_password(@user)
                OR EXISTS (SELECT FROM wecan.user_logins WHERE user_id = @user AND login_provider <> @provider)
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("provider", NpgsqlDbType.Text, AppleProvider);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<List<Guid>> SignOutAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            UPDATE wecan.user_sessions SET revoked_at = @now
            WHERE user_id = @user AND revoked_at IS NULL
            RETURNING authorization_id
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        var ended = new List<Guid>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                ended.Add(reader.GetGuid(0));
            }
        }

        return ended;
    }
}
