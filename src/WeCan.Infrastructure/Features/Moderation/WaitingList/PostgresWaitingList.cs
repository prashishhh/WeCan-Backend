using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.WaitingList;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.WaitingList;

/// <summary>Reads <c>wecan.staff_queue</c>, the view that every feature with a staff check adds to.</summary>
internal sealed class PostgresWaitingList(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource) : IWaitingList
{
    public async Task<WaitingWork> ListAsync(Guid staffId, int most, CancellationToken cancellationToken)
    {
        // One statement, so the counts fit the items.
        await using var command = dataSource.CreateCommand("""
            WITH queue AS MATERIALIZED (
                SELECT *, wecan.staff_may_handle(@staff, subject_id) AS mine FROM wecan.staff_queue
            )
            SELECT t.waiting, t.others, i.kind, i.item_id, i.target_type, i.subject_id, u.username, i.is_critical,
                   i.urgent_since, i.waiting_since
            FROM (SELECT count(*) FILTER (WHERE mine)::int AS waiting, count(*) FILTER (WHERE NOT mine)::int AS others
                  FROM queue) t
            LEFT JOIN LATERAL (
                SELECT * FROM queue WHERE mine ORDER BY is_critical DESC, is_urgent DESC, waiting_since, item_id LIMIT @most
            ) i ON true
            LEFT JOIN wecan.users u ON u.id = i.subject_id
            ORDER BY i.is_critical DESC, i.is_urgent DESC, i.waiting_since, i.item_id
            """);
        command.Add("staff", NpgsqlDbType.Uuid, staffId);
        command.Add("most", NpgsqlDbType.Integer, most);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var items = new List<WaitingItem>();
        var (waiting, others) = (0, 0);
        while (await reader.ReadAsync(cancellationToken))
        {
            (waiting, others) = (reader.GetInt32(0), reader.GetInt32(1));
            if (!await reader.IsDBNullAsync(2, cancellationToken))
            {
                items.Add(new WaitingItem((QueueItemKind)reader.GetInt16(2), reader.GetGuid(3),
                    await reader.IsDBNullAsync(4, cancellationToken) ? null : (ReportTarget)reader.GetInt16(4),
                    await reader.IsDBNullAsync(5, cancellationToken) ? null : reader.GetGuid(5),
                    await reader.TextAsync(6, cancellationToken), reader.GetBoolean(7),
                    await reader.TimeAsync(8, cancellationToken),
                    await reader.GetFieldValueAsync<DateTimeOffset>(9, cancellationToken)));
            }
        }

        return new WaitingWork(items, waiting, others);
    }
}
