using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Users.AccountNames;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Registration;
using WeCan.Infrastructure.Features.Registration.CompleteRegistration;
using WeCan.Infrastructure.Features.Users.AccountDeletion;

namespace WeCan.Infrastructure.Features.Users.AccountNames;

/// <summary>Display name and username changes on the dedicated account names role.</summary>
/// <remarks>
/// <para>
/// Each change locks the account row first, so it is serialized with deactivation, deletion and another change of the
/// same account, and rechecks the status and the cooldown under that lock. A rename then takes the per-username
/// advisory locks of the old and the new name, in ordinal order so two renames can never wait on each other. Account
/// creation and the hold written at deletion take the same locks, so a name is never claimed twice and a hold is
/// never missed.
/// </para>
/// <para>
/// Times are truncated to the microsecond, as PostgreSQL stores them, so the cooldown read back later is exact.
/// </para>
/// </remarks>
internal sealed class PostgresAccountNames(
    [FromKeyedServices(DependencyInjection.AccountNamesDatabase)] NpgsqlDataSource dataSource) : IAccountNames
{
    private const string LockedAccount = """
        SELECT u.username, u.username_changed_at, p.display_name, p.display_name_changed_at,
               EXISTS (SELECT FROM wecan.name_requirements r
                       WHERE r.user_id = u.id AND r.name_kind = 1 AND r.met_at IS NULL),
               EXISTS (SELECT FROM wecan.name_requirements r
                       WHERE r.user_id = u.id AND r.name_kind = 2 AND r.met_at IS NULL)
        FROM wecan.users u JOIN wecan.user_profiles p ON p.user_id = u.id
        WHERE u.id = @user AND u.status = 1 AND u.username IS NOT NULL
        """;

    public async Task<AccountNamesState?> ReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(LockedAccount);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? await StateAsync(reader, cancellationToken) : null;
    }

    public async Task<UsernameCheck?> CheckUsernameAsync(Guid userId, string username, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        AccountNamesState? state;
        await using (var command = new NpgsqlCommand(LockedAccount, connection))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            state = await reader.ReadAsync(cancellationToken) ? await StateAsync(reader, cancellationToken) : null;
        }

        // The order of the rules is the one of ChangeUsernameAsync.
        if (state is null)
        {
            return null;
        }

        if (string.Equals(state.Username, username, StringComparison.Ordinal))
        {
            return state.UsernameRequired ? UsernameCheck.NotAllowed : UsernameCheck.Free;
        }

        if (await WasRefusedAsync(connection, transaction: null, userId, NameKind.Username, username, cancellationToken))
        {
            return UsernameCheck.NotAllowed;
        }

        return await IsTakenAsync(connection, transaction: null, username, RegistrationSql.Truncate(now),
            cancellationToken) ? UsernameCheck.Taken : UsernameCheck.Free;
    }

    public async Task<NameChange> ChangeDisplayNameAsync(Guid userId, string displayName, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAccountAsync(connection, transaction, userId, cancellationToken) is not { } state)
        {
            return new NameChange.Unavailable();
        }

        if (string.Equals(state.DisplayName, displayName, StringComparison.Ordinal))
        {
            return new NameChange.Saved(displayName, state.DisplayNameChangedAt);
        }

        if (!state.DisplayNameRequired
            && NameChangeRules.NextDisplayNameChange(state.DisplayNameChangedAt, now) is { } next)
        {
            return new NameChange.TooSoon(next);
        }

        if (await WasRefusedAsync(connection, transaction, userId, NameKind.DisplayName, displayName,
            cancellationToken))
        {
            return new NameChange.NotAllowed();
        }

        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.user_profiles SET display_name = @name, display_name_changed_at = @now WHERE user_id = @user
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("name", NpgsqlDbType.Text, displayName);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await MeetRequirementAsync(connection, transaction, userId, NameKind.DisplayName, now, cancellationToken);
        await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.DisplayNameChanged, now,
            cancellationToken, userId);
        await transaction.CommitAsync(cancellationToken);
        return new NameChange.Saved(displayName, now);
    }

    public async Task<NameChange> ChangeUsernameAsync(Guid userId, string username, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAccountAsync(connection, transaction, userId, cancellationToken) is not { } state)
        {
            return new NameChange.Unavailable();
        }

        // Usernames are stored in lowercase, so a change of letter case alone arrives here as the same value.
        if (string.Equals(state.Username, username, StringComparison.Ordinal))
        {
            // The placeholder that staff left behind is no answer to a required change.
            if (state.UsernameRequired)
            {
                return new NameChange.NotAllowed();
            }

            return new NameChange.Saved(username, state.UsernameChangedAt);
        }

        if (!state.UsernameRequired
            && NameChangeRules.NextUsernameChange(state.UsernameChangedAt, now) is { } next)
        {
            return new NameChange.TooSoon(next);
        }

        if (await WasRefusedAsync(connection, transaction, userId, NameKind.Username, username, cancellationToken))
        {
            return new NameChange.NotAllowed();
        }

        foreach (var name in new[] { state.Username, username }.Order(StringComparer.Ordinal))
        {
            await PostgresAccountDeletions.LockAsync(connection, transaction,
                PostgresRegistrationCompletions.UsernameLockPrefix + name, cancellationToken);
        }

        if (await IsTakenAsync(connection, transaction, username, now, cancellationToken))
        {
            return new NameChange.Taken();
        }

        // The old name is held for 30 days; a longer hold already on it is kept.
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.users
            SET username = @name, normalized_username = upper(@name), username_changed_at = @now,
                concurrency_stamp = gen_random_uuid()::text
            WHERE id = @user;
            INSERT INTO wecan.username_holds (username, release_at) VALUES (@old, @release)
            ON CONFLICT (username) DO UPDATE SET release_at = greatest(wecan.username_holds.release_at, @release);
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("name", NpgsqlDbType.Varchar, username);
            command.Add("old", NpgsqlDbType.Varchar, state.Username);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("release", NpgsqlDbType.TimestampTz, NameChangeRules.RenamedUsernameReleaseAt(now));
            try
            {
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (PostgresException failure) when (failure.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                // Only a writer that skipped the username lock can get here; the transaction is rolled back.
                return new NameChange.Taken();
            }
        }

        await MeetRequirementAsync(connection, transaction, userId, NameKind.Username, now, cancellationToken);
        await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.UsernameChanged, now,
            cancellationToken, userId);
        await transaction.CommitAsync(cancellationToken);
        return new NameChange.Saved(username, now);
    }

    private static async Task<AccountNamesState?> LockAccountAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(LockedAccount + " FOR UPDATE OF u, p", connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? await StateAsync(reader, cancellationToken) : null;
    }

    private static async Task<AccountNamesState> StateAsync(NpgsqlDataReader reader,
        CancellationToken cancellationToken) =>
        new(reader.GetString(2), reader.GetString(0),
            await reader.IsDBNullAsync(3, cancellationToken)
                ? null
                : await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken),
            await reader.IsDBNullAsync(1, cancellationToken)
                ? null
                : await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken),
            reader.GetBoolean(4), reader.GetBoolean(5));

    // Whether an account uses the name or it is held. A rename asks under the lock of the name.
    private static async Task<bool> IsTakenAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        string username, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT FROM wecan.users WHERE normalized_username = upper(@name))
                OR EXISTS (SELECT FROM wecan.username_holds WHERE username = @name AND release_at > @now)
            """, connection, transaction);
        command.Add("name", NpgsqlDbType.Varchar, username);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    // A person cannot answer the team with the name it refused.
    private static async Task<bool> WasRefusedAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid userId, NameKind kind, string name, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT FROM wecan.name_requirements
                           WHERE user_id = @user AND name_kind = @kind AND lower(refused_name) = lower(@name))
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("kind", NpgsqlDbType.Smallint, (short)kind);
        command.Add("name", NpgsqlDbType.Text, name);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task MeetRequirementAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, NameKind kind, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            UPDATE wecan.name_requirements SET met_at = greatest(@now, required_at)
            WHERE user_id = @user AND name_kind = @kind AND met_at IS NULL
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("kind", NpgsqlDbType.Smallint, (short)kind);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
