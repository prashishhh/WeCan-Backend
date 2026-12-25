using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using OpenIddict.Abstractions;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Staff;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Login.Sessions;
using WeCan.Infrastructure.Features.Registration;
using WeCan.Infrastructure.Features.Users.AccountDeletion;

namespace WeCan.Infrastructure.Features.Moderation.Accounts;

/// <summary>Warnings, suspensions and bans on the moderation role.</summary>
/// <remarks>
/// <para>
/// A restriction takes the lock that admits devices before the account row, as deactivating does. A sign-in either
/// finishes before it, and its session is signed out here, or starts after it and finds the account no longer active.
/// </para>
/// <para>
/// A deactivated account, or one waiting for its deletion, keeps its status. The open restriction then decides what it
/// becomes when the person comes back, through the trigger <c>apply_account_restriction</c>.
/// </para>
/// </remarks>
internal sealed class PostgresAccountRestrictions(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource,
    IOpenIddictAuthorizationManager authorizations) : IAccountRestrictions
{
    private const int EndedPerRun = 500;

    /// <summary>A locked account.</summary>
    internal sealed record LockedAccount(string? Email, RestrictionKind? Restriction);

    public async Task<DecisionOutcome> WarnAsync(AccountAction action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var (account, refused) = await StartAsync(connection, transaction, action.UserId, action.Decision.StaffId,
            cancellationToken);
        if (account is null)
        {
            return refused!;
        }

        if (!await AnswerCaseAsync(connection, transaction, action, cancellationToken))
        {
            return new DecisionOutcome.NotFound();
        }

        await ModerationSql.NotifyAsync(connection, transaction, action.UserId, AccountNoticeKind.Warning, action.Rule,
            removed: null, action.Decision.At, cancellationToken);
        await ModerationSql.RecordAsync(connection, transaction, StaffActionKind.Warned, action.Decision,
            new ModerationSql.Details(action.UserId, action.CaseId, action.Rule), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done(account.Email);
    }

    public async Task<DecisionOutcome> RequireNewNameAsync(AccountAction action, NameKind kind,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var (account, refused) = await StartAsync(connection, transaction, action.UserId, action.Decision.StaffId,
            cancellationToken);
        if (account is null)
        {
            return refused!;
        }

        await using (var command = new NpgsqlCommand("SELECT wecan.require_new_name(@user, @kind, @now)", connection,
            transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, action.UserId);
            command.Add("kind", NpgsqlDbType.Smallint, (short)kind);
            command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(action.Decision.At));
            if (!(bool)(await command.ExecuteScalarAsync(cancellationToken))!)
            {
                return new DecisionOutcome.AlreadyRequired();
            }
        }

        if (!await AnswerCaseAsync(connection, transaction, action, cancellationToken))
        {
            return new DecisionOutcome.NotFound();
        }

        await ModerationSql.NotifyAsync(connection, transaction, action.UserId, kind == NameKind.Username
                ? AccountNoticeKind.NewUsernameRequired : AccountNoticeKind.NewDisplayNameRequired, action.Rule,
            removed: null, action.Decision.At, cancellationToken);
        await ModerationSql.RecordAsync(connection, transaction, kind == NameKind.Username
                ? StaffActionKind.UsernameRefused : StaffActionKind.DisplayNameRefused, action.Decision,
            new ModerationSql.Details(action.UserId, action.CaseId, action.Rule), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done(account.Email);
    }

    public Task<DecisionOutcome> SuspendAsync(AccountAction action, DateTimeOffset endsAt,
        CancellationToken cancellationToken) =>
        RestrictAsync(action, RestrictionKind.Suspension, endsAt, cancellationToken);

    public Task<DecisionOutcome> BanAsync(AccountAction action, CancellationToken cancellationToken) =>
        RestrictAsync(action, RestrictionKind.Ban, endsAt: null, cancellationToken);

    public async Task<DecisionOutcome> LiftAsync(Guid userId, bool mayEndBan, StaffDecision decision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var (account, refused) = await StartAsync(connection, transaction, userId, decision.StaffId,
            cancellationToken);
        switch (account)
        {
            case null:
                return refused!;
            case { Restriction: null }:
                return new DecisionOutcome.NotRestricted();
            case { Restriction: RestrictionKind.Ban } when !mayEndBan:
                return new DecisionOutcome.BanStays();
        }

        var email = await EndAsync(connection, transaction, userId, decision.At, cancellationToken);
        await ModerationSql.RecordAsync(connection, transaction, StaffActionKind.RestrictionLifted, decision,
            new ModerationSql.Details(userId), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done(email);
    }

    public async Task<IReadOnlyList<EndedSuspension>> EndDueAsync(DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var at = RegistrationSql.Truncate(now);
        var due = new List<Guid>();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using (var command = new NpgsqlCommand("""
            SELECT r.user_id FROM wecan.account_restrictions r JOIN wecan.users u ON u.id = r.user_id AND u.status <> 5
            WHERE r.ended_at IS NULL AND r.ends_at <= @now
            ORDER BY r.ends_at LIMIT @most
            """, connection))
        {
            command.Add("now", NpgsqlDbType.TimestampTz, at);
            command.Add("most", NpgsqlDbType.Integer, EndedPerRun);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                due.Add(reader.GetGuid(0));
            }
        }

        var ended = new List<EndedSuspension>();
        foreach (var userId in due)
        {
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            // Another server or a member of the team may have ended or replaced it since it was listed.
            if (await LockAccountAsync(connection, transaction, userId, cancellationToken) is not null
                && await IsDueAsync(connection, transaction, userId, at, cancellationToken))
            {
                var email = await EndAsync(connection, transaction, userId, at, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                ended.Add(new EndedSuspension(userId, email));
            }
        }

        return ended;
    }

    private async Task<DecisionOutcome> RestrictAsync(AccountAction action, RestrictionKind kind,
        DateTimeOffset? endsAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        var at = RegistrationSql.Truncate(action.Decision.At);
        var signedOut = new List<Guid>();
        string? email;
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        {
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            var (account, refused) = await StartAsync(connection, transaction, action.UserId, action.Decision.StaffId,
                cancellationToken);
            if (account is null)
            {
                return refused!;
            }

            // Only a ban follows a suspension. To change the length of a suspension, staff lift it first.
            if (account.Restriction is { } inForce
                && (kind == RestrictionKind.Suspension || inForce == RestrictionKind.Ban))
            {
                return new DecisionOutcome.AlreadyRestricted();
            }

            if (!await AnswerCaseAsync(connection, transaction, action, cancellationToken))
            {
                return new DecisionOutcome.NotFound();
            }

            await using (var command = new NpgsqlCommand("""
                UPDATE wecan.account_restrictions SET ended_at = greatest(@now, started_at)
                WHERE user_id = @user AND ended_at IS NULL;
                INSERT INTO wecan.account_restrictions (id, user_id, kind, rule, started_at, ends_at)
                VALUES (@id, @user, @kind, @rule, @now, @ends);
                UPDATE wecan.users SET status = @status WHERE id = @user AND status IN (1, 2);
                UPDATE wecan.discovery_profiles SET visible_since = NULL, consent_document_id = NULL
                WHERE user_id = @user AND visible_since IS NOT NULL;
                UPDATE wecan.password_reset_tokens SET revoked_at = greatest(@now, issued_at)
                WHERE user_id = @user AND revoked_at IS NULL;
                UPDATE wecan.user_sessions SET revoked_at = @now
                WHERE user_id = @user AND revoked_at IS NULL
                RETURNING authorization_id;
                """, connection, transaction))
            {
                command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
                command.Add("user", NpgsqlDbType.Uuid, action.UserId);
                command.Add("kind", NpgsqlDbType.Smallint, (short)kind);
                command.Add("rule", NpgsqlDbType.Smallint, (short)action.Rule);
                command.Add("status", NpgsqlDbType.Smallint,
                    (short)(kind == RestrictionKind.Ban ? AccountStatus.Banned : AccountStatus.Suspended));
                command.Add("now", NpgsqlDbType.TimestampTz, at);
                command.Add("ends", NpgsqlDbType.TimestampTz,
                    endsAt is { } ends ? RegistrationSql.Truncate(ends) : DBNull.Value);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                do
                {
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        if (!await reader.IsDBNullAsync(0, cancellationToken))
                        {
                            signedOut.Add(reader.GetGuid(0));
                        }
                    }
                }
                while (await reader.NextResultAsync(cancellationToken));
            }

            await ModerationSql.RecordAsync(connection, transaction,
                kind == RestrictionKind.Ban ? StaffActionKind.Banned : StaffActionKind.Suspended, action.Decision,
                new ModerationSql.Details(action.UserId, action.CaseId, action.Rule, endsAt), cancellationToken);
            await RegistrationSql.RecordEventAsync(connection, transaction,
                kind == RestrictionKind.Ban ? AccountEvents.Banned : AccountEvents.Suspended, at, cancellationToken,
                action.UserId);
            await transaction.CommitAsync(cancellationToken);
            email = account.Email;
        }

        // The sessions already fail every request; revoking their token server entries completes the sign-out.
        foreach (var authorizationId in signedOut)
        {
            if (await authorizations.FindByIdAsync(authorizationId.ToString("D"), CancellationToken.None)
                is { } authorization)
            {
                await authorizations.TryRevokeAsync(authorization, CancellationToken.None);
            }
        }

        return new DecisionOutcome.Done(email, signedOut.Count);
    }

    // Locks the account and checks who may decide about it. Returns the account, or why nothing happens.
    internal static async Task<(LockedAccount? Account, DecisionOutcome? Refused)> StartAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId, Guid staffId,
        CancellationToken cancellationToken)
    {
        if (await LockAccountAsync(connection, transaction, userId, cancellationToken) is not { } account)
        {
            return (null, new DecisionOutcome.NotFound());
        }

        return await ModerationSql.MayHandleAsync(connection, transaction, staffId, userId, cancellationToken)
            ? (account, null) : (null, new DecisionOutcome.ConflictOfInterest());
    }

    private static async Task<LockedAccount?> LockAccountAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, CancellationToken cancellationToken)
    {
        await PostgresAccountDeletions.LockAsync(connection, transaction,
            PostgresDeviceSessions.AdmissionLockPrefix + userId.ToString("D"), cancellationToken);
        string? email;
        await using (var command = new NpgsqlCommand("""
            SELECT CASE WHEN email_confirmed THEN email END FROM wecan.users
            WHERE id = @user AND status <> 5 AND username IS NOT NULL FOR NO KEY UPDATE
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            email = await reader.TextAsync(0, cancellationToken);
        }

        await using var restriction = new NpgsqlCommand(
            "SELECT kind FROM wecan.account_restrictions WHERE user_id = @user AND ended_at IS NULL", connection,
            transaction);
        restriction.Add("user", NpgsqlDbType.Uuid, userId);
        return new LockedAccount(email, await restriction.ExecuteScalarAsync(cancellationToken) is short kind
            ? (RestrictionKind)kind : null);
    }

    private static async Task<bool> IsDueAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT FROM wecan.account_restrictions
                           WHERE user_id = @user AND ended_at IS NULL AND ends_at <= @now)
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    // Ends the restriction first, because the trigger on accounts refuses "active" while one is open. Returns the
    // address to tell, unless the person has deactivated the account or asked to delete it.
    internal static async Task<string?> EndAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var at = RegistrationSql.Truncate(now);
        await using (var restriction = new NpgsqlCommand("""
            UPDATE wecan.account_restrictions SET ended_at = greatest(@now, started_at)
            WHERE user_id = @user AND ended_at IS NULL
            """, connection, transaction))
        {
            restriction.Add("user", NpgsqlDbType.Uuid, userId);
            restriction.Add("now", NpgsqlDbType.TimestampTz, at);
            await restriction.ExecuteNonQueryAsync(cancellationToken);
        }

        string? email;
        await using (var account = new NpgsqlCommand("""
            UPDATE wecan.users SET status = 1 WHERE id = @user AND status IN (2, 6)
            RETURNING CASE WHEN email_confirmed THEN email END
            """, connection, transaction))
        {
            account.Add("user", NpgsqlDbType.Uuid, userId);
            email = await account.ExecuteScalarAsync(cancellationToken) as string;
        }

        await RegistrationSql.RecordEventAsync(connection, transaction, AccountEvents.RestrictionEnded, at,
            cancellationToken, userId);
        return email;
    }

    // Closes the case that the action answers. An action may also name a case that was closed a moment ago, for example
    // when its content was removed first. Returns false when the case is about somebody else or does not exist.
    private static async Task<bool> AnswerCaseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        AccountAction action, CancellationToken cancellationToken)
    {
        if (action.CaseId is not { } caseId)
        {
            return true;
        }

        if (await ModerationSql.LockCaseAsync(connection, transaction, caseId, cancellationToken) is not { } answered
            || answered.SubjectId != action.UserId)
        {
            return false;
        }

        if (!answered.IsOpen)
        {
            return true;
        }

        await ModerationSql.CloseCaseAsync(connection, transaction, caseId, ReportCaseOutcome.AccountAction,
            action.Decision.At, cancellationToken);
        return true;
    }
}
