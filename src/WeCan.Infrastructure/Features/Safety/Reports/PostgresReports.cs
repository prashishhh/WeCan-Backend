using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Safety.Reports;
using WeCan.Domain.Features.Safety;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Safety.Reports;

/// <summary>Reports on the Safety role, which adds them but never reads their note or copied text.</summary>
/// <remarks>
/// The reports of one person take turns on a lock of their own, so several at once can neither pass the daily limit nor
/// record the same thing twice for the same reason.
/// </remarks>
internal sealed class PostgresReports(
    [FromKeyedServices(DependencyInjection.SafetyDatabase)] NpgsqlDataSource dataSource) : IReports
{
    public async Task<ReportFiling> FileAsync(NewReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        var now = RegistrationSql.Truncate(report.At);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, report.ReporterId, cancellationToken))
        {
            return new ReportFiling.NotEligible();
        }

        await using (var turn = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('reports:' || @user::text, 0))", connection, transaction))
        {
            turn.Add("user", NpgsqlDbType.Uuid, report.ReporterId);
            await turn.ExecuteNonQueryAsync(cancellationToken);
        }

        if (await OpenReportAsync(connection, transaction, report, cancellationToken) is { } earlier)
        {
            return new ReportFiling.Filed(earlier);
        }

        if (await LimitEndsAsync(connection, transaction, report, now, cancellationToken) is { } ends)
        {
            return new ReportFiling.LimitReached(ends - now);
        }

        var id = Guid.CreateVersion7();
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.reports (id, reporter_id, target_type, target_id, subject_id, reason, note, content_copy,
                                       created_at)
            SELECT @id, @user, @type, @target, t.subject_id, @reason, @note, t.content_copy, @now
            FROM wecan.report_target(@user, @type, @target) t
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("user", NpgsqlDbType.Uuid, report.ReporterId);
        command.Add("type", NpgsqlDbType.Smallint, (short)report.Target);
        command.Add("target", NpgsqlDbType.Uuid, report.TargetId);
        command.Add("reason", NpgsqlDbType.Smallint, (short)report.Reason);
        command.Add("note", NpgsqlDbType.Text, (object?)report.Note?.Value ?? DBNull.Value);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
        {
            return new ReportFiling.NotFound();
        }

        await transaction.CommitAsync(cancellationToken);
        return new ReportFiling.Filed(id);
    }

    private static async Task<Guid?> OpenReportAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        NewReport report, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT id FROM wecan.reports
            WHERE reporter_id = @user AND target_type = @type AND target_id = @target AND status = 1
              AND reason = @reason
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, report.ReporterId);
        command.Add("type", NpgsqlDbType.Smallint, (short)report.Target);
        command.Add("target", NpgsqlDbType.Uuid, report.TargetId);
        command.Add("reason", NpgsqlDbType.Smallint, (short)report.Reason);
        return (Guid?)await command.ExecuteScalarAsync(cancellationToken);
    }

    // Urgent and ordinary reports have a limit each. It is reached while its last allowed report is younger than the
    // window, and ends when that one leaves it.
    private static async Task<DateTimeOffset?> LimitEndsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, NewReport report, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var urgent = ReportRules.IsUrgent(report.Reason);
        await using var command = new NpgsqlCommand("""
            SELECT created_at + @window FROM wecan.reports
            WHERE reporter_id = @user AND created_at > @now - @window AND (reason = ANY(@urgent)) = @is_urgent
            ORDER BY created_at DESC OFFSET @before LIMIT 1
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, report.ReporterId);
        command.Add("urgent", NpgsqlDbType.Array | NpgsqlDbType.Smallint,
            Enum.GetValues<ReportReason>().Where(ReportRules.IsUrgent).Select(reason => (short)reason).ToArray());
        command.Add("is_urgent", NpgsqlDbType.Boolean, urgent);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("window", NpgsqlDbType.Interval, ReportRules.Window);
        command.Add("before", NpgsqlDbType.Integer,
            (urgent ? ReportRules.UrgentPerWindow : ReportRules.PerWindow) - 1);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken)
            : null;
    }
}
