using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Moderation.Photos;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.ReportCases;

/// <summary>Report cases on the moderation role.</summary>
/// <remarks>
/// A decision locks the case. A report that arrives at the same moment either joins before, and is counted, or waits and
/// opens a new case.
/// </remarks>
internal sealed class PostgresReportCases(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource) : IReportCases
{
    private static readonly JsonSerializerOptions CopyFormat = new(JsonSerializerDefaults.Web);

    private sealed record OpenCase(ReportTarget Target, Guid TargetId, Guid SubjectId);

    public async Task<ReportCase?> OpenAsync(StaffAccess by, Guid caseId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(by);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        ReportCase found;
        await using (var command = new NpgsqlCommand("""
            SELECT c.target_type, c.target_id, c.subject_id, u.username, p.display_name, u.status, c.is_critical,
                   c.urgent_since, (SELECT count(*)::int FROM wecan.reports r WHERE r.case_id = c.id),
                   EXISTS (SELECT FROM wecan.reports r WHERE r.case_id = c.id AND r.reason = @child_abuse),
                   c.opened_at, c.closed_at, c.outcome
            FROM wecan.report_cases c
            JOIN wecan.users u ON u.id = c.subject_id
            LEFT JOIN wecan.user_profiles p ON p.user_id = u.id
            WHERE c.id = @case AND wecan.staff_may_handle(@staff, c.subject_id)
            """, connection, transaction))
        {
            command.Add("case", NpgsqlDbType.Uuid, caseId);
            command.Add("staff", NpgsqlDbType.Uuid, by.StaffId);
            command.Add("child_abuse", NpgsqlDbType.Smallint, (short)ReportReason.ChildAbuse);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            found = new ReportCase(caseId, (ReportTarget)reader.GetInt16(0), reader.GetGuid(1),
                new ReviewedPerson(reader.GetGuid(2), await reader.TextAsync(3, cancellationToken),
                    await reader.TextAsync(4, cancellationToken), (AccountStatus)reader.GetInt16(5)),
                reader.GetBoolean(6), await reader.TimeAsync(7, cancellationToken), reader.GetBoolean(9),
                await reader.GetFieldValueAsync<DateTimeOffset>(10, cancellationToken),
                await reader.TimeAsync(11, cancellationToken),
                await reader.IsDBNullAsync(12, cancellationToken) ? null : (ReportCaseOutcome)reader.GetInt16(12),
                reader.GetInt32(8), [], []);
        }

        await RecordOpeningAsync(connection, transaction, by.StaffId, found, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var reports = await ReportsAsync(connection, caseId, cancellationToken);
        if (found.IsRestricted && !by.IsManager)
        {
            return found with { Reports = [.. reports.Select(report => report with { Note = null, Copy = null })] };
        }

        var photos = reports.SelectMany(report => report.Copy is { } copy
            ? copy.Cover is { } cover ? [.. copy.Photos ?? [], cover] : copy.Photos ?? []
            : []).Distinct().ToArray();
        return found with
        {
            Reports = reports,
            Photos = photos.Length == 0
                ? [] : await PhotoSql.OfCaseAsync(connection, found.Subject.Id, photos, cancellationToken)
        };
    }

    public Task<DecisionOutcome> DismissAsync(Guid caseId, int seenReports, StaffDecision decision,
        CancellationToken cancellationToken) =>
        DecideAsync(caseId, seenReports, decision, ReportCaseOutcome.NoAction, rule: null, cancellationToken);

    public Task<DecisionOutcome> RemoveContentAsync(Guid caseId, ReportReason rule, StaffDecision decision,
        CancellationToken cancellationToken) =>
        DecideAsync(caseId, seenReports: null, decision, ReportCaseOutcome.ContentRemoved, rule, cancellationToken);

    public async Task<int> RemoveCopiesAsync(DateTimeOffset closedBefore, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            UPDATE wecan.reports SET note = NULL, content_copy = NULL
            WHERE status = 2 AND content_copy IS NOT NULL AND closed_at < @before
            """);
        command.Add("before", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(closedBefore));
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Reading evidence is recorded before it is shown. The first look also stops the reminders for the case.
    private static async Task RecordOpeningAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid staffId, ReportCase found, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await ModerationSql.RecordAsync(connection, transaction, StaffActionKind.CaseOpened,
            new StaffDecision(staffId, Reason: null, now), new ModerationSql.Details(found.Subject.Id, found.Id),
            cancellationToken);
        await using var command = new NpgsqlCommand("""
            UPDATE wecan.report_cases SET first_opened_at = @now
            WHERE id = @case AND first_opened_at IS NULL AND closed_at IS NULL
            """, connection, transaction);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("case", NpgsqlDbType.Uuid, found.Id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<DecisionOutcome> DecideAsync(Guid caseId, int? seenReports, StaffDecision decision,
        ReportCaseOutcome outcome, ReportReason? rule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        // A case that this person may not decide about looks like a missing one, as on the page of the case.
        if (await LockAsync(connection, transaction, caseId, cancellationToken) is not { } open
            || !await ModerationSql.MayHandleAsync(connection, transaction, decision.StaffId, open.SubjectId,
                cancellationToken))
        {
            return new DecisionOutcome.NotFound();
        }

        if (seenReports is { } seen
            && await CountAsync(connection, transaction, caseId, cancellationToken) > seen)
        {
            return new DecisionOutcome.CaseChanged();
        }

        if (rule is { } broken)
        {
            await using (var remove = new NpgsqlCommand(
                "SELECT wecan.remove_reported_content(@type, @target, @now)", connection, transaction))
            {
                remove.Add("type", NpgsqlDbType.Smallint, (short)open.Target);
                remove.Add("target", NpgsqlDbType.Uuid, open.TargetId);
                remove.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
                await remove.ExecuteNonQueryAsync(cancellationToken);
            }

            await ModerationSql.NotifyAsync(connection, transaction, open.SubjectId, AccountNoticeKind.ContentRemoved,
                broken, open.Target, decision.At, cancellationToken);
        }

        await ModerationSql.CloseCaseAsync(connection, transaction, caseId, outcome, decision.At, cancellationToken);
        await ModerationSql.RecordAsync(connection, transaction,
            rule is null ? StaffActionKind.ReportDismissed : StaffActionKind.ContentRemoved, decision,
            new ModerationSql.Details(open.SubjectId, caseId, rule), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    private static async Task<OpenCase?> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid caseId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT target_type, target_id, subject_id FROM wecan.report_cases
            WHERE id = @case AND closed_at IS NULL AND subject_id IS NOT NULL FOR UPDATE
            """, connection, transaction);
        command.Add("case", NpgsqlDbType.Uuid, caseId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new OpenCase((ReportTarget)reader.GetInt16(0), reader.GetGuid(1), reader.GetGuid(2)) : null;
    }

    private static async Task<int> CountAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid caseId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT count(*)::int FROM wecan.reports WHERE case_id = @case", connection, transaction);
        command.Add("case", NpgsqlDbType.Uuid, caseId);
        return (int)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<List<ReviewedReport>> ReportsAsync(NpgsqlConnection connection, Guid caseId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT r.id, r.reporter_id, u.username, r.reason, r.note, r.content_copy::text, r.created_at
            FROM wecan.reports r JOIN wecan.users u ON u.id = r.reporter_id
            WHERE r.case_id = @case ORDER BY r.created_at DESC, r.id DESC LIMIT @most
            """, connection);
        command.Add("case", NpgsqlDbType.Uuid, caseId);
        command.Add("most", NpgsqlDbType.Integer, ModerationRules.ReportsShown);
        var reports = new List<ReviewedReport>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var copy = await reader.TextAsync(5, cancellationToken);
            reports.Add(new ReviewedReport(reader.GetGuid(0), reader.GetGuid(1),
                await reader.TextAsync(2, cancellationToken), (ReportReason)reader.GetInt16(3),
                await reader.TextAsync(4, cancellationToken),
                copy is null ? null : JsonSerializer.Deserialize<ReportedCopy>(copy, CopyFormat),
                await reader.GetFieldValueAsync<DateTimeOffset>(6, cancellationToken)));
        }

        return reports;
    }
}
