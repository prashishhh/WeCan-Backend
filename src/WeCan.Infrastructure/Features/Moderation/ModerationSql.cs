using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Media;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation;

/// <summary>Statements shared by the stores that save decisions of staff.</summary>
/// <remarks>
/// A decision locks the account first, when it changes one, and then the case. The account is locked without blocking
/// rows that refer to it, because a new report about the person refers to it while it waits for the case.
/// </remarks>
internal static class ModerationSql
{
    /// <summary>What a decision is recorded with, besides who, why and when.</summary>
    internal sealed record Details(Guid? UserId = null, Guid? CaseId = null, ReportReason? Rule = null,
        DateTimeOffset? EndsAt = null, string? Word = null, Guid? PhotoId = null, PhotoRefusal? Refusal = null,
        ReportTarget? Record = null, Guid? RecordId = null, DiscoveryFeature? Feature = null);

    /// <summary>
    /// Whether this member of the team may decide about this person. Asked inside each decision, so a staff account
    /// closed a moment ago decides nothing more.
    /// </summary>
    public static async Task<bool> MayHandleAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid staffId, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.staff_may_handle(@staff, @user)", connection,
            transaction);
        command.Add("staff", NpgsqlDbType.Uuid, staffId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>Adds a decision to the record of staff actions.</summary>
    public static async Task RecordAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        StaffActionKind kind, StaffDecision decision, Details details, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.staff_actions (id, staff_id, kind, reason, created_at, subject_user_id, case_id, rule,
                                             ends_at, word, photo_id, refusal, record_type, record_id,
                                             feature)
            VALUES (@id, @staff, @kind, @reason, @now, @user, @case, @rule, @ends, @word, @photo, @refusal,
                    @type, @record, @feature)
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("staff", NpgsqlDbType.Uuid, decision.StaffId);
        command.Add("kind", NpgsqlDbType.Smallint, (short)kind);
        command.Add("reason", NpgsqlDbType.Text, (object?)decision.Reason?.Value ?? DBNull.Value);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
        command.Add("user", NpgsqlDbType.Uuid, (object?)details.UserId ?? DBNull.Value);
        command.Add("case", NpgsqlDbType.Uuid, (object?)details.CaseId ?? DBNull.Value);
        command.Add("rule", NpgsqlDbType.Smallint, details.Rule is { } rule ? (short)rule : DBNull.Value);
        command.Add("ends", NpgsqlDbType.TimestampTz,
            details.EndsAt is { } ends ? RegistrationSql.Truncate(ends) : DBNull.Value);
        command.Add("word", NpgsqlDbType.Text, (object?)details.Word ?? DBNull.Value);
        command.Add("photo", NpgsqlDbType.Uuid, (object?)details.PhotoId ?? DBNull.Value);
        command.Add("refusal", NpgsqlDbType.Smallint, details.Refusal is { } refusal ? (short)refusal : DBNull.Value);
        command.Add("type", NpgsqlDbType.Smallint, details.Record is { } record ? (short)record : DBNull.Value);
        command.Add("record", NpgsqlDbType.Uuid, (object?)details.RecordId ?? DBNull.Value);
        command.Add("feature", NpgsqlDbType.Smallint, details.Feature is { } feature ? (short)feature : DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Closes a locked case with every report in it, and tells the reporters that their report was reviewed. They do not
    /// learn the outcome.
    /// </summary>
    public static async Task CloseCaseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid caseId,
        ReportCaseOutcome outcome, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The clocks of two servers may differ a little, so nothing closes before it was opened.
        await using var command = new NpgsqlCommand("""
            UPDATE wecan.report_cases SET closed_at = greatest(@now, opened_at), outcome = @outcome WHERE id = @case;
            WITH closed AS (
                UPDATE wecan.reports SET status = 2, closed_at = greatest(@now, created_at)
                WHERE case_id = @case AND status = 1
                RETURNING id, reporter_id
            )
            INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
            SELECT @reviewed, reporter_id, id, false, @now FROM closed;
            """, connection, transaction);
        command.Add("case", NpgsqlDbType.Uuid, caseId);
        command.Add("outcome", NpgsqlDbType.Smallint, (short)outcome);
        command.Add("reviewed", NpgsqlDbType.Smallint, (short)NotificationKind.ReportReviewed);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>A locked case.</summary>
    /// <param name="SubjectId">The person it is about.</param>
    /// <param name="IsOpen">False when it was decided already.</param>
    internal sealed record LockedCase(Guid SubjectId, Guid TargetId, bool IsOpen);

    /// <summary>
    /// Locks a case that an action answers, or returns null when there is none. One about a place is decided with the
    /// place.
    /// </summary>
    public static async Task<LockedCase?> LockCaseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid caseId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT subject_id, target_id, closed_at IS NULL FROM wecan.report_cases
            WHERE id = @case AND subject_id IS NOT NULL FOR UPDATE
            """, connection, transaction);
        command.Add("case", NpgsqlDbType.Uuid, caseId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new LockedCase(reader.GetGuid(0), reader.GetGuid(1), reader.GetBoolean(2)) : null;
    }

    /// <summary>Tells a person that something of theirs was decided. The notification names the record itself.</summary>
    public static async Task TellAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        NotificationKind kind, Guid userId, Guid subjectId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
            VALUES (@kind, @user, @subject, false, @now)
            """, connection, transaction);
        command.Add("kind", NpgsqlDbType.Smallint, (short)kind);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("subject", NpgsqlDbType.Uuid, subjectId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Leaves a notice for the person, which the app opens from a notification.</summary>
    public static async Task NotifyAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        AccountNoticeKind kind, ReportReason rule, ReportTarget? removed, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.account_notices (id, user_id, kind, rule, target_type, created_at)
            VALUES (@id, @user, @kind, @rule, @removed, @now);
            INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
            VALUES (@notification, @user, @id, false, @now);
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("kind", NpgsqlDbType.Smallint, (short)kind);
        command.Add("rule", NpgsqlDbType.Smallint, (short)rule);
        command.Add("removed", NpgsqlDbType.Smallint, removed is { } target ? (short)target : DBNull.Value);
        command.Add("notification", NpgsqlDbType.Smallint, (short)(kind switch
        {
            AccountNoticeKind.Warning => NotificationKind.WarningReceived,
            AccountNoticeKind.ContentRemoved => NotificationKind.ContentRemoved,
            _ => NotificationKind.NewNameRequired
        }));
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>A text column, or null.</summary>
    public static async Task<string?> TextAsync(this NpgsqlDataReader reader, int column,
        CancellationToken cancellationToken) =>
        await reader.IsDBNullAsync(column, cancellationToken) ? null : reader.GetString(column);

    /// <summary>A time column, or null.</summary>
    public static async Task<DateTimeOffset?> TimeAsync(this NpgsqlDataReader reader, int column,
        CancellationToken cancellationToken) =>
        await reader.IsDBNullAsync(column, cancellationToken)
            ? null : await reader.GetFieldValueAsync<DateTimeOffset>(column, cancellationToken);
}
