using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using OpenIddict.Abstractions;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Login.Sessions;
using WeCan.Infrastructure.Features.Login.SignInMethods;
using WeCan.Infrastructure.Features.Moderation.BanRecords;
using WeCan.Infrastructure.Features.Registration;
using WeCan.Infrastructure.Features.Registration.CompleteRegistration;

namespace WeCan.Infrastructure.Features.Users.AccountDeletion;

/// <summary>Account deletions on the account deletion role.</summary>
/// <remarks>
/// <para>
/// A request and a cancellation take the account's device admission lock, the lock every sign-in holds while it
/// starts a session, before they lock the account row. A sign-in either finishes before the request, and its session
/// is signed out here, or starts after it and finds the account no longer active. The sessions are ended in the
/// database before the commit, so their tokens fail every request from then on; the token server's authorizations are
/// revoked after the commit.
/// </para>
/// <para>
/// Completion also takes the account's sign-in methods lock and the username's lock, the locks linking and sign-up take,
/// so no link or claim of the name can slip in while the account is emptied. The username hold is written in the same
/// transaction that clears the name.
/// </para>
/// </remarks>
internal sealed class PostgresAccountDeletions(
    [FromKeyedServices(DependencyInjection.AccountDeletionDatabase)] NpgsqlDataSource dataSource,
    IOpenIddictAuthorizationManager authorizations, BanCodes bans) : IAccountDeletions
{
    /// <summary>The lock that lets one account at a time be emptied. It is always taken first.</summary>
    private const string CompletionLock = "account-deletion-completion";

    public Task<DeletionRequestOutcome> RequestAsync(Guid userId, Guid sessionId, DateTimeOffset signedInSince,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        ScheduleAsync(userId, new SessionProof(sessionId, signedInSince), stamp: null, now, cancellationToken);

    public Task<DeletionRequestOutcome> RequestProvenAsync(Guid userId, string? credentialStamp, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        ScheduleAsync(userId, session: null, credentialStamp, now, cancellationToken);

    /// <summary>The session of the app that asks, and since when it must have signed in.</summary>
    private sealed record SessionProof(Guid Id, DateTimeOffset SignedInSince);

    // From the app only an active account asks, with its session. From the account page any account that may ask does.
    private async Task<DeletionRequestOutcome> ScheduleAsync(Guid userId, SessionProof? session, string? stamp,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var at = RegistrationSql.Truncate(now);
        var dueAt = AccountDeletionRules.DueAt(at);
        var ended = new List<Guid>();
        string? email;
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        {
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await LockAsync(connection, transaction, PostgresDeviceSessions.AdmissionLockPrefix + userId.ToString("D"),
                cancellationToken);
            var account = await LockAccountAsync(connection, transaction, userId, cancellationToken);
            if (account is null || !(session is null
                    ? AccountPageRules.MayAskForDeletion(account.Status) && MatchesStamp(account, stamp)
                    : account.Status == AccountStatus.Active))
            {
                return new DeletionRequestOutcome.Unavailable();
            }

            if (session is not null
                && await RefuseSessionAsync(connection, transaction, userId, session, at, cancellationToken)
                    is { } refused)
            {
                return refused;
            }

            await using (var command = new NpgsqlCommand("""
                UPDATE wecan.users
                SET status = 4, deletion_requested_at = @now, deletion_due_at = @due, deactivated_at = NULL
                WHERE id = @user;
                UPDATE wecan.discovery_profiles SET visible_since = NULL, consent_document_id = NULL
                WHERE user_id = @user AND visible_since IS NOT NULL;
                UPDATE wecan.password_reset_tokens SET revoked_at = greatest(@now, issued_at)
                WHERE user_id = @user AND revoked_at IS NULL;
                UPDATE wecan.user_sessions SET revoked_at = @now
                WHERE user_id = @user AND revoked_at IS NULL
                RETURNING authorization_id;
                """, connection, transaction))
            {
                command.Add("user", NpgsqlDbType.Uuid, userId);
                command.Add("now", NpgsqlDbType.TimestampTz, at);
                command.Add("due", NpgsqlDbType.TimestampTz, dueAt);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                do
                {
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        if (!await reader.IsDBNullAsync(0, cancellationToken))
                        {
                            ended.Add(reader.GetGuid(0));
                        }
                    }
                }
                while (await reader.NextResultAsync(cancellationToken));
            }

            await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.DeletionRequested, at,
                cancellationToken, userId);
            await transaction.CommitAsync(cancellationToken);
            email = account.Email;
        }

        foreach (var authorizationId in ended)
        {
            await RevokeAuthorizationAsync(authorizationId);
        }

        return new DeletionRequestOutcome.Scheduled(dueAt, email, ended.Count);
    }

    // Why the session of the app may not ask, or null when it may.
    private static async Task<DeletionRequestOutcome?> RefuseSessionAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, SessionProof session, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT greatest(created_at, confirmed_at) >= @since FROM wecan.user_sessions
            WHERE id = @session AND user_id = @user AND revoked_at IS NULL AND expires_at > @now
            """, connection, transaction);
        command.Add("session", NpgsqlDbType.Uuid, session.Id);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("since", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(session.SignedInSince));
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return await command.ExecuteScalarAsync(cancellationToken) switch
        {
            true => null,
            false => new DeletionRequestOutcome.SignInTooOld(),
            _ => new DeletionRequestOutcome.Unavailable()
        };
    }

    public async Task<DateTimeOffset?> FindPendingAsync(Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT deletion_due_at FROM wecan.users WHERE id = @user AND status = 4 AND deletion_due_at > @now
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        return await command.ExecuteScalarAsync(cancellationToken) is DateTime dueAt
            ? new DateTimeOffset(DateTime.SpecifyKind(dueAt, DateTimeKind.Utc))
            : null;
    }

    public async Task CreateCancelChoiceAsync(Guid userId, string token, string? credentialStamp,
        DateTimeOffset now, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        await using var command = dataSource.CreateCommand("""
            INSERT INTO wecan.deletion_cancellations (id, user_id, token_hash, credential_stamp, created_at, expires_at)
            VALUES (@id, @user, @hash, @stamp, @now, @expires)
            """);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("hash", NpgsqlDbType.Bytea, Hash(token));
        command.Parameters.Add(new NpgsqlParameter("stamp", NpgsqlDbType.Text)
        {
            Value = (object?)credentialStamp ?? DBNull.Value
        });
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("expires", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(expiresAt));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<DeletionCancelOutcome> CancelAsync(string token, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        var at = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);

        // The choice is used up on its own, before anything else, so it works once whatever follows.
        Guid userId;
        string? stamp;
        await using (var consume = new NpgsqlCommand("""
            UPDATE wecan.deletion_cancellations SET used_at = @now
            WHERE token_hash = @hash AND used_at IS NULL AND expires_at > @now
            RETURNING user_id, credential_stamp
            """, connection))
        {
            consume.Add("hash", NpgsqlDbType.Bytea, Hash(token));
            consume.Add("now", NpgsqlDbType.TimestampTz, at);
            await using var reader = await consume.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return new DeletionCancelOutcome.Expired();
            }

            userId = reader.GetGuid(0);
            stamp = await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1);
        }

        return await KeepAsync(connection, userId, stamp, at, cancellationToken);
    }

    public async Task<DeletionCancelOutcome> CancelProvenAsync(Guid userId, string? credentialStamp,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await KeepAsync(connection, userId, credentialStamp, RegistrationSql.Truncate(now), cancellationToken);
    }

    // The trigger on accounts turns "active" into suspended or banned while a restriction is in force.
    private static async Task<DeletionCancelOutcome> KeepAsync(NpgsqlConnection connection, Guid userId, string? stamp,
        DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await LockAsync(connection, transaction, PostgresDeviceSessions.AdmissionLockPrefix + userId.ToString("D"),
            cancellationToken);
        var account = await LockAccountAsync(connection, transaction, userId, cancellationToken);
        // A password reset since the sign-in changed the stamp: the password that made the choice is no longer valid.
        if (account is not { Status: AccountStatus.PendingDeletion, DueAt: { } dueAt } pending || dueAt <= at
            || !MatchesStamp(pending, stamp))
        {
            return new DeletionCancelOutcome.Expired();
        }

        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.users SET status = 1, deletion_requested_at = NULL, deletion_due_at = NULL WHERE id = @user
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.DeletionCancelled, at,
            cancellationToken, userId);
        await transaction.CommitAsync(cancellationToken);
        return new DeletionCancelOutcome.Cancelled(userId, pending.Email, stamp);
    }

    public async Task<IReadOnlyList<CompletedDeletion>> CompleteDueAsync(DateTimeOffset now, int limit,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        var at = RegistrationSql.Truncate(now);
        var due = new List<Guid>();
        await using (var command = dataSource.CreateCommand("""
            SELECT id FROM wecan.users WHERE status = 4 AND deletion_due_at <= @now
            ORDER BY deletion_due_at LIMIT @limit
            """))
        {
            command.Add("now", NpgsqlDbType.TimestampTz, at);
            command.Add("limit", NpgsqlDbType.Integer, limit);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                due.Add(reader.GetGuid(0));
            }
        }

        var completed = new List<CompletedDeletion>(due.Count);
        foreach (var userId in due)
        {
            if (await CompleteOneAsync(userId, at, cancellationToken) is { } deletion)
            {
                completed.Add(deletion);
            }
        }

        return completed;
    }

    private async Task<CompletedDeletion?> CompleteOneAsync(Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        // One at a time on all servers: of two members who leave the same chat at the same moment, neither would see
        // that the other one is gone, and the empty chat would stay.
        await LockAsync(connection, transaction, CompletionLock, cancellationToken);
        await LockAsync(connection, transaction, PostgresDeviceSessions.AdmissionLockPrefix + userId.ToString("D"),
            cancellationToken);
        await LockAsync(connection, transaction, PostgresProviderLinks.AccountLock + userId.ToString("D"),
            cancellationToken);
        var account = await LockAccountAsync(connection, transaction, userId, cancellationToken);
        // Cancelled, or already completed by another server, since the list was read.
        if (account is not { Status: AccountStatus.PendingDeletion, DueAt: { } dueAt } pending || dueAt > now)
        {
            return null;
        }

        if (pending.Username is { } username)
        {
            await LockAsync(connection, transaction, PostgresRegistrationCompletions.UsernameLockPrefix + username,
                cancellationToken);
            await using var hold = new NpgsqlCommand("""
                INSERT INTO wecan.username_holds (username, release_at) VALUES (@name, @release)
                ON CONFLICT (username) DO UPDATE
                SET release_at = greatest(wecan.username_holds.release_at, EXCLUDED.release_at)
                """, connection, transaction);
            hold.Add("name", NpgsqlDbType.Varchar, username);
            hold.Add("release", NpgsqlDbType.TimestampTz, AccountDeletionRules.UsernameReleaseAt(now));
            await hold.ExecuteNonQueryAsync(cancellationToken);
        }

        await KeepBanCodesAsync(connection, transaction, userId, now, cancellationToken);

        // Every row with personal or sign-in data goes. Consent history and security events stay, attached to an
        // identifier that no longer leads to a person; ended sessions are removed by session cleanup.
        await using (var command = new NpgsqlCommand("""
            DELETE FROM wecan.apple_refresh_tokens
            WHERE provider_key IN (SELECT provider_key FROM wecan.user_logins
                                   WHERE user_id = @user AND login_provider = 'Apple');
            DELETE FROM wecan.user_logins WHERE user_id = @user;
            SELECT wecan.forget_photos(@user, @now);
            SELECT wecan.delete_band_data(@user);
            DELETE FROM wecan.discovery_profiles WHERE user_id = @user;
            DELETE FROM wecan.blocks WHERE blocker_id = @user OR blocked_id = @user;
            DELETE FROM wecan.saved_items WHERE user_id = @user;
            DELETE FROM wecan.account_notices WHERE user_id = @user;
            DELETE FROM wecan.name_requirements WHERE user_id = @user;
            DELETE FROM wecan.people_choices WHERE user_id = @user OR other_id = @user;
            DELETE FROM wecan.connections WHERE low_id = @user OR high_id = @user;
            DELETE FROM wecan.now_invitations WHERE inviter_id = @user;
            DELETE FROM wecan.activity_members WHERE user_id = @user;
            DELETE FROM wecan.activities WHERE host_id = @user;
            DELETE FROM wecan.event_registrations WHERE user_id = @user;
            DELETE FROM wecan.events WHERE organizer_id = @user;
            DELETE FROM wecan.opportunity_applications WHERE applicant_id = @user;
            DELETE FROM wecan.opportunities WHERE publisher_id = @user;
            DELETE FROM wecan.now_sessions WHERE user_id = @user;
            DELETE FROM wecan.content_checks WHERE owner_id = @user;
            DELETE FROM wecan.communities c USING wecan.community_members m
            WHERE m.community_id = c.id AND m.user_id = @user AND m.role = 4 AND c.opened_at IS NULL;
            UPDATE wecan.community_members SET invited_by = NULL WHERE invited_by = @user;
            DELETE FROM wecan.community_members WHERE user_id = @user;
            UPDATE wecan.community_posts
            SET author_id = NULL, text = NULL, deleted_at = coalesce(deleted_at, greatest(@now, created_at))
            WHERE author_id = @user;
            UPDATE wecan.community_replies
            SET author_id = NULL, text = NULL, deleted_at = coalesce(deleted_at, greatest(@now, created_at))
            WHERE author_id = @user;
            DELETE FROM wecan.outbox_events WHERE recipient_id = @user OR actor_id = @user;
            DELETE FROM wecan.notifications WHERE user_id = @user OR actor_id = @user;
            DELETE FROM wecan.push_devices WHERE user_id = @user;
            DELETE FROM wecan.notification_settings WHERE user_id = @user;
            UPDATE wecan.messages SET sender_id = NULL, text = NULL, client_message_id = NULL WHERE sender_id = @user;
            WITH mine AS (
                DELETE FROM wecan.conversation_members WHERE user_id = @user RETURNING conversation_id)
            DELETE FROM wecan.conversations c
            WHERE c.id IN (SELECT conversation_id FROM mine)
              AND NOT EXISTS (SELECT FROM wecan.conversation_members m
                              WHERE m.conversation_id = c.id AND m.user_id <> @user);
            DELETE FROM wecan.user_profiles WHERE user_id = @user;
            DELETE FROM wecan.user_claims WHERE user_id = @user;
            DELETE FROM wecan.user_tokens WHERE user_id = @user;
            DELETE FROM wecan.verification_challenges WHERE user_id = @user;
            DELETE FROM wecan.session_selections WHERE user_id = @user;
            DELETE FROM wecan.password_reset_tokens WHERE user_id = @user;
            DELETE FROM wecan.deletion_cancellations WHERE user_id = @user;
            DELETE FROM wecan.account_page_visits WHERE user_id = @user;
            DELETE FROM wecan.appeals WHERE user_id = @user;
            DELETE FROM wecan.sign_up_reviews WHERE user_id = @user;
            UPDATE wecan.users SET
                status = 5, deleted_at = @now, deletion_requested_at = NULL, deletion_due_at = NULL,
                username = NULL, normalized_username = NULL, email = NULL, normalized_email = NULL,
                email_confirmed = false, phone_number = NULL, phone_number_confirmed = false, password_hash = NULL,
                security_stamp = @stamp, concurrency_stamp = @concurrency, display_name = NULL, issuer = NULL,
                subject = NULL, lockout_end = NULL, access_failed_count = 0, two_factor_enabled = false
            WHERE id = @user;
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            command.Add("stamp", NpgsqlDbType.Text, Guid.NewGuid().ToString("N").ToUpperInvariant());
            command.Add("concurrency", NpgsqlDbType.Text, Guid.NewGuid().ToString("D"));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.Deleted, now, cancellationToken,
            userId);
        await transaction.CommitAsync(cancellationToken);
        return new CompletedDeletion(userId, pending.Email);
    }

    // The contacts of a banned person are about to be free for a new sign-up. Only keyed codes of them stay, for a limited
    // time (decision C41). For everybody else the first statement returns nothing.
    private async Task KeepBanCodesAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!bans.IsOn)
        {
            return;
        }

        var kinds = new List<short>();
        var codes = new List<byte[]>();
        await using (var contacts = new NpgsqlCommand("SELECT kind, contact FROM wecan.contacts_of_banned(@user)",
            connection, transaction))
        {
            contacts.Add("user", NpgsqlDbType.Uuid, userId);
            await using var reader = await contacts.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                kinds.Add(reader.GetInt16(0));
                codes.Add(bans.Of((BanIdentifierKind)reader.GetInt16(0), reader.GetString(1)));
            }
        }

        if (codes.Count == 0)
        {
            return;
        }

        await using var command = new NpgsqlCommand("SELECT wecan.keep_ban_codes(@user, @kinds, @codes, @now, @until)",
            connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("kinds", NpgsqlDbType.Array | NpgsqlDbType.Smallint, kinds.ToArray());
        command.Add("codes", NpgsqlDbType.Array | NpgsqlDbType.Bytea, codes.ToArray());
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("until", NpgsqlDbType.TimestampTz, bans.KeptUntil(now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private sealed record LockedAccount(AccountStatus Status, string? Email, string? Username, string? SecurityStamp,
        DateTimeOffset? DueAt);

    private static bool MatchesStamp(LockedAccount account, string? stamp) =>
        stamp is null || string.Equals(account.SecurityStamp, stamp, StringComparison.Ordinal);

    private static async Task<LockedAccount?> LockAccountAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT status, CASE WHEN email_confirmed THEN email END, username, security_stamp, deletion_due_at
            FROM wecan.users WHERE id = @user FOR UPDATE
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new LockedAccount(
            (AccountStatus)reader.GetInt16(0),
            await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1),
            await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetString(2),
            await reader.IsDBNullAsync(3, cancellationToken) ? null : reader.GetString(3),
            await reader.IsDBNullAsync(4, cancellationToken)
                ? null
                : new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime(4), DateTimeKind.Utc)));
    }

    /// <summary>Takes a transaction-level advisory lock by name, as the sign-in, linking and sign-up code does.</summary>
    internal static async Task LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string name,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@name, 0))",
            connection, transaction);
        command.Add("name", NpgsqlDbType.Text, name);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Only a hash of the random choice token is stored; the token itself has 256 bits, so no key is needed.
    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    // The sessions already fail every request; revoking their token server entries completes the sign-out.
    private async Task RevokeAuthorizationAsync(Guid authorizationId)
    {
        if (await authorizations.FindByIdAsync(authorizationId.ToString("D"), CancellationToken.None)
            is { } authorization)
        {
            await authorizations.TryRevokeAsync(authorization, CancellationToken.None);
        }
    }
}
