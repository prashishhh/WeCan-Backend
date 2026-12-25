using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.ActionRecord;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Media;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.ActionRecord;

/// <summary>The record of staff actions, read on the moderation role.</summary>
internal sealed class PostgresStaffActionRecord(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource) : IStaffActionRecord
{
    public async Task<Page<RecordedAction>> ListAsync(Guid managerId, Guid? by, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand("""
            SELECT a.id, a.kind, a.staff_id, s.name, t.name, a.subject_user_id, u.username, a.case_id, a.rule,
                   a.ends_at, a.word, a.reason, a.created_at,
                   a.photo_id, a.refusal, a.record_type, a.record_id, a.feature
            FROM wecan.staff_actions a
            LEFT JOIN wecan.staff_accounts s ON s.id = a.staff_id
            LEFT JOIN wecan.staff_accounts t ON t.id = a.subject_staff_id
            LEFT JOIN wecan.users u ON u.id = a.subject_user_id
            WHERE (@by::uuid IS NULL OR a.staff_id = @by)
              AND (@at::timestamptz IS NULL OR (a.created_at, a.id) < (@at, @id))
              AND NOT EXISTS (SELECT FROM wecan.staff_accounts me
                              WHERE me.id = @manager AND me.app_user_id = a.subject_user_id)
            ORDER BY a.created_at DESC, a.id DESC LIMIT @most
            """);
        command.Add("by", NpgsqlDbType.Uuid, (object?)by ?? DBNull.Value);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("id", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("manager", NpgsqlDbType.Uuid, managerId);
        command.Add("most", NpgsqlDbType.Integer, page.Fetch);
        var actions = new List<RecordedAction>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            actions.Add(new RecordedAction(reader.GetGuid(0), (StaffActionKind)reader.GetInt16(1),
                await IdAsync(reader, 2, cancellationToken), await reader.TextAsync(3, cancellationToken),
                await reader.TextAsync(4, cancellationToken), await IdAsync(reader, 5, cancellationToken),
                await reader.TextAsync(6, cancellationToken), await IdAsync(reader, 7, cancellationToken),
                await reader.IsDBNullAsync(8, cancellationToken) ? null : (ReportReason)reader.GetInt16(8),
                await reader.TimeAsync(9, cancellationToken), await reader.TextAsync(10, cancellationToken),
                await IdAsync(reader, 13, cancellationToken),
                await reader.IsDBNullAsync(14, cancellationToken) ? null : (PhotoRefusal)reader.GetInt16(14),
                await reader.IsDBNullAsync(15, cancellationToken) ? null : (ReportTarget)reader.GetInt16(15),
                await IdAsync(reader, 16, cancellationToken),
                await reader.IsDBNullAsync(17, cancellationToken) ? null : (DiscoveryFeature)reader.GetInt16(17),
                await reader.TextAsync(11, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(12, cancellationToken)));
        }

        return page.ToPage(actions, action => new PageCursor(action.At, action.Id));
    }

    private static async Task<Guid?> IdAsync(NpgsqlDataReader reader, int column,
        CancellationToken cancellationToken) =>
        await reader.IsDBNullAsync(column, cancellationToken) ? null : reader.GetGuid(column);
}
