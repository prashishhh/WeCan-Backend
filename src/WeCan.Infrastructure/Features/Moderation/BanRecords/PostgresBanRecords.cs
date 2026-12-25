using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.BanRecords;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.BanRecords;

/// <summary>What is kept after a ban, on the moderation role, which can read no code.</summary>
/// <remarks>
/// A decision locks the kept ban first. Ending the ban lets the trigger <c>forget_ended_ban</c> remove everything kept
/// about it, in the same transaction.
/// </remarks>
internal sealed class PostgresBanRecords(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource) : IBanRecords
{
    // Who set the ban r, from the record of staff actions, which holds it with the same time.
    private const string BanDecision = """
        LEFT JOIN LATERAL (
            SELECT s.staff_id, s.reason FROM wecan.staff_actions s
            WHERE s.subject_user_id = r.user_id AND s.kind = 10 AND s.created_at = r.started_at
            ORDER BY s.id DESC LIMIT 1) f ON true
        """;

    // Nobody handles their own old or new account, or those of their connections and the team.
    private const string MayHandle = """
        wecan.staff_may_handle(@staff, r.user_id)
        AND (v.user_id IS NULL OR wecan.staff_may_handle(@staff, v.user_id))
        """;

    private sealed record Waiting(Guid BanId, Guid BannedUserId, bool IsStopped, short[] Matched, bool MayHandle);

    public async Task<SignUpReview?> OpenAsync(Guid staffId, Guid reviewId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        SignUpReview review;
        Guid bannedId;
        await using (var command = new NpgsqlCommand($"""
            SELECT v.user_id, v.matched, r.rule, r.started_at, b.expires_at, v.explanation, v.sent_at, m.name, f.reason,
                   coalesce(f.staff_id = @staff, false), r.user_id
            FROM wecan.sign_up_reviews v
            JOIN wecan.ban_records b ON b.restriction_id = v.restriction_id AND b.expires_at > @now
            JOIN wecan.account_restrictions r ON r.id = v.restriction_id
            {BanDecision}
            LEFT JOIN wecan.staff_accounts m ON m.id = f.staff_id
            WHERE v.id = @review AND v.decided_at IS NULL AND {MayHandle}
            """, connection, transaction))
        {
            command.Add("review", NpgsqlDbType.Uuid, reviewId);
            command.Add("staff", NpgsqlDbType.Uuid, staffId);
            command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            review = new SignUpReview(reviewId,
                await reader.IsDBNullAsync(0, cancellationToken) ? null : reader.GetGuid(0),
                [.. (await reader.GetFieldValueAsync<short[]>(1, cancellationToken)).Cast<BanIdentifierKind>()],
                new AccountRestriction(RestrictionKind.Ban, (ReportReason)reader.GetInt16(2),
                    await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken), EndsAt: null),
                await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken),
                await reader.TextAsync(5, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(6, cancellationToken),
                await reader.TextAsync(7, cancellationToken), await reader.TextAsync(8, cancellationToken),
                reader.GetBoolean(9));
            bannedId = reader.GetGuid(10);
        }

        await ModerationSql.RecordAsync(connection, transaction, StaffActionKind.AccountOpened,
            new StaffDecision(staffId, Reason: null, now), new ModerationSql.Details(bannedId), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return review;
    }

    public async Task<DecisionOutcome> DecideAsync(Guid reviewId, SignUpReviewAnswer answer, StaffDecision decision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await LockAsync(connection, transaction, reviewId, decision, cancellationToken) is not { } waiting)
        {
            return new DecisionOutcome.NotFound();
        }

        if (!waiting.MayHandle)
        {
            return new DecisionOutcome.ConflictOfInterest();
        }

        if (waiting.IsStopped
            && await IsForSomebodyElseAsync(connection, transaction, waiting.BanId, decision.StaffId, cancellationToken))
        {
            return new DecisionOutcome.OtherPersonNeeded();
        }

        // The first statement belongs to the end of a ban, the other two to every other answer.
        await using (var command = new NpgsqlCommand(answer == SignUpReviewAnswer.BanEnds
            ? "UPDATE wecan.account_restrictions SET ended_at = greatest(@now, started_at) WHERE id = @ban"
            : """
              UPDATE wecan.sign_up_reviews SET decided_at = greatest(@now, sent_at), answer = @answer WHERE id = @review;
              DELETE FROM wecan.ban_identifiers WHERE restriction_id = @ban AND kind = ANY (@matched) AND @answer = 1;
              """, connection, transaction))
        {
            command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
            command.Add("ban", NpgsqlDbType.Uuid, waiting.BanId);
            if (answer != SignUpReviewAnswer.BanEnds)
            {
                command.Add("review", NpgsqlDbType.Uuid, reviewId);
                command.Add("answer", NpgsqlDbType.Smallint, (short)answer);
                command.Add("matched", NpgsqlDbType.Array | NpgsqlDbType.Smallint, waiting.Matched);
            }

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await ModerationSql.RecordAsync(connection, transaction, answer switch
        {
            SignUpReviewAnswer.DifferentPerson => StaffActionKind.BanMatchCleared,
            SignUpReviewAnswer.MatchStays => StaffActionKind.BanMatchKept,
            SignUpReviewAnswer.BanEnds => StaffActionKind.RestrictionLifted,
            _ => throw new ArgumentOutOfRangeException(nameof(answer), answer, "Unknown answer.")
        }, decision, new ModerationSql.Details(waiting.BannedUserId), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    public Task<int> RemoveExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        ExecuteAsync("DELETE FROM wecan.ban_records WHERE expires_at <= @at", now, cancellationToken);

    public Task<int> RemoveTextsAsync(DateTimeOffset decidedBefore, CancellationToken cancellationToken) =>
        ExecuteAsync("""
            UPDATE wecan.sign_up_reviews SET explanation = NULL WHERE explanation IS NOT NULL AND decided_at < @at
            """, decidedBefore, cancellationToken);

    public async Task<int> RemoveOldAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT wecan.forget_old_records(@before)");
        command.Add("before", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(before));
        return (int)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private async Task<int> ExecuteAsync(string sql, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(sql);
        command.Add("at", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(at));
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Locks the restriction, so two managers never decide about the same ban at once, then reads the review again.
    private static async Task<Waiting?> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid reviewId, StaffDecision decision, CancellationToken cancellationToken)
    {
        await using (var restriction = new NpgsqlCommand("""
            SELECT FROM wecan.account_restrictions
            WHERE id = (SELECT restriction_id FROM wecan.sign_up_reviews WHERE id = @review) FOR UPDATE
            """, connection, transaction))
        {
            restriction.Add("review", NpgsqlDbType.Uuid, reviewId);
            await restriction.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var command = new NpgsqlCommand($"""
            SELECT r.id, r.user_id, v.user_id IS NULL, v.matched, {MayHandle}
            FROM wecan.sign_up_reviews v
            JOIN wecan.ban_records b ON b.restriction_id = v.restriction_id AND b.expires_at > @now
            JOIN wecan.account_restrictions r ON r.id = v.restriction_id AND r.ended_at IS NULL
            WHERE v.id = @review AND v.decided_at IS NULL
            """, connection, transaction);
        command.Add("review", NpgsqlDbType.Uuid, reviewId);
        command.Add("staff", NpgsqlDbType.Uuid, decision.StaffId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new Waiting(reader.GetGuid(0), reader.GetGuid(1), reader.GetBoolean(2),
                await reader.GetFieldValueAsync<short[]>(3, cancellationToken), reader.GetBoolean(4))
            : null;
    }

    // As with an appeal: whoever set the ban leaves a stopped sign-up to another manager, if the team has one.
    private static async Task<bool> IsForSomebodyElseAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid banId, Guid staffId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT EXISTS (
                SELECT FROM wecan.account_restrictions r
                {BanDecision}
                JOIN wecan.staff_accounts o ON o.id <> @staff AND o.status = 2 AND o.role = 2
                WHERE r.id = @ban AND f.staff_id = @staff AND wecan.staff_may_handle(o.id, r.user_id))
            """, connection, transaction);
        command.Add("ban", NpgsqlDbType.Uuid, banId);
        command.Add("staff", NpgsqlDbType.Uuid, staffId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
