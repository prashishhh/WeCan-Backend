using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Appeals;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Moderation.Accounts;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.Appeals;

/// <summary>Appeals on the moderation role.</summary>
/// <remarks>
/// A decision takes the same locks as lifting a restriction, so an appeal is never decided about a restriction that ended
/// a moment ago.
/// </remarks>
internal sealed class PostgresAppeals(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource) : IAppeals
{
    // Who set the restriction r, from the record of staff actions, which holds it with the same time.
    private const string FirstDecision = """
        LEFT JOIN LATERAL (
            SELECT s.staff_id, s.reason FROM wecan.staff_actions s
            WHERE s.subject_user_id = r.user_id AND s.kind IN (9, 10) AND s.created_at = r.started_at
            ORDER BY s.id DESC LIMIT 1) f ON true
        """;

    public async Task<Appeal?> OpenAsync(Guid staffId, Guid appealId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await ReadAsync(connection, transaction, staffId, appealId, cancellationToken) is not { } appeal)
        {
            return null;
        }

        await ModerationSql.RecordAsync(connection, transaction, StaffActionKind.AccountOpened,
            new StaffDecision(staffId, Reason: null, now), new ModerationSql.Details(appeal.Person.Id),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return appeal;
    }

    public async Task<DecisionOutcome> DecideAsync(Guid appealId, bool accept, bool mayDecideBan,
        StaffDecision decision, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await PersonAsync(connection, transaction, appealId, cancellationToken) is not { } userId)
        {
            return new DecisionOutcome.NotFound();
        }

        var (account, refused) = await PostgresAccountRestrictions.StartAsync(connection, transaction, userId,
            decision.StaffId, cancellationToken);
        if (account is null)
        {
            return refused!;
        }

        if (account.Restriction == RestrictionKind.Ban && !mayDecideBan)
        {
            return new DecisionOutcome.BanStays();
        }

        if (await IsForSomebodyElseAsync(connection, transaction, appealId, decision.StaffId, cancellationToken))
        {
            return new DecisionOutcome.OtherPersonNeeded();
        }

        // Read again under the lock of the account: somebody else may have decided, or lifted the restriction.
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.appeals a SET decided_at = greatest(@now, a.sent_at), accepted = @accept
            FROM wecan.account_restrictions r
            WHERE a.id = @appeal AND a.decided_at IS NULL AND r.id = a.restriction_id AND r.ended_at IS NULL
            """, connection, transaction))
        {
            command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
            command.Add("accept", NpgsqlDbType.Boolean, accept);
            command.Add("appeal", NpgsqlDbType.Uuid, appealId);
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return new DecisionOutcome.NotFound();
            }
        }

        var email = accept
            ? await PostgresAccountRestrictions.EndAsync(connection, transaction, userId, decision.At,
                cancellationToken)
            : account.Email;
        await ModerationSql.RecordAsync(connection, transaction,
            accept ? StaffActionKind.AppealAccepted : StaffActionKind.AppealRefused, decision,
            new ModerationSql.Details(userId), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done(email);
    }

    public async Task<int> RemoveTextsAsync(DateTimeOffset decidedBefore, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "UPDATE wecan.appeals SET text = NULL WHERE text IS NOT NULL AND decided_at < @before");
        command.Add("before", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decidedBefore));
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<Appeal?> ReadAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid staffId, Guid appealId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT u.id, u.username, n.display_name, u.status, r.kind, r.rule, r.started_at, r.ends_at, a.text, a.sent_at,
                   m.name, f.reason, coalesce(f.staff_id = @staff, false)
            FROM wecan.appeals a
            JOIN wecan.account_restrictions r ON r.id = a.restriction_id AND r.ended_at IS NULL
            JOIN wecan.users u ON u.id = a.user_id
            LEFT JOIN wecan.user_profiles n ON n.user_id = u.id
            {FirstDecision}
            LEFT JOIN wecan.staff_accounts m ON m.id = f.staff_id
            WHERE a.id = @appeal AND a.decided_at IS NULL AND wecan.staff_may_handle(@staff, u.id)
            """, connection, transaction);
        command.Add("appeal", NpgsqlDbType.Uuid, appealId);
        command.Add("staff", NpgsqlDbType.Uuid, staffId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new Appeal(appealId,
            new ReviewedPerson(reader.GetGuid(0), await reader.TextAsync(1, cancellationToken),
                await reader.TextAsync(2, cancellationToken), (AccountStatus)reader.GetInt16(3)),
            new AccountRestriction((RestrictionKind)reader.GetInt16(4), (ReportReason)reader.GetInt16(5),
                await reader.GetFieldValueAsync<DateTimeOffset>(6, cancellationToken),
                await reader.TimeAsync(7, cancellationToken)),
            reader.GetString(8), await reader.GetFieldValueAsync<DateTimeOffset>(9, cancellationToken),
            await reader.TextAsync(10, cancellationToken), await reader.TextAsync(11, cancellationToken),
            reader.GetBoolean(12));
    }

    private static async Task<Guid?> PersonAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid appealId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT user_id FROM wecan.appeals WHERE id = @appeal AND decided_at IS NULL", connection, transaction);
        command.Add("appeal", NpgsqlDbType.Uuid, appealId);
        return await command.ExecuteScalarAsync(cancellationToken) is Guid userId ? userId : null;
    }

    // Whether the decider set the restriction, and somebody else on the team could decide instead. A team of one decides
    // alone, because otherwise nobody would ever answer.
    private static async Task<bool> IsForSomebodyElseAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid appealId, Guid staffId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT EXISTS (
                SELECT FROM wecan.appeals a JOIN wecan.account_restrictions r ON r.id = a.restriction_id
                {FirstDecision}
                JOIN wecan.staff_accounts o ON o.id <> @staff AND o.status = 2 AND (r.kind = 1 OR o.role = 2)
                WHERE a.id = @appeal AND f.staff_id = @staff AND wecan.staff_may_handle(o.id, a.user_id))
            """, connection, transaction);
        command.Add("appeal", NpgsqlDbType.Uuid, appealId);
        command.Add("staff", NpgsqlDbType.Uuid, staffId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
