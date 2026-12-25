using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.StaffAlerts;
using WeCan.Domain.Features.Moderation;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.StaffAlerts;

/// <summary>Alerts for the team on the staff role, the only one that reads the addresses of the team.</summary>
internal sealed class PostgresStaffAlerts(
    [FromKeyedServices(DependencyInjection.StaffDatabase)] NpgsqlDataSource dataSource) : IStaffAlerts
{
    public async Task<int> DeliverAsync(DateTimeOffset now,
        Func<string, StaffAlert, CancellationToken, Task<bool>> sendAsync, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sendAsync);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var alerts = await ClaimAsync(connection, transaction, now, cancellationToken);
        var sent = 0;
        foreach (var (email, alert) in alerts)
        {
            sent += await sendAsync(email, alert, cancellationToken) ? 1 : 0;
        }

        // When some of the team were told, the others are not told twice: one person who knows is enough.
        if (sent > 0 || alerts.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return sent;
    }

    private static async Task<List<(string Email, StaffAlert Alert)>> ClaimAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT email, critical, urgent, overdue
            FROM wecan.claim_staff_alerts(@now, @critical, @urgent, @ordinary)
            """, connection, transaction);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("critical", NpgsqlDbType.Interval, ModerationRules.CriticalReminderAfter);
        command.Add("urgent", NpgsqlDbType.Interval, ModerationRules.UrgentReminderAfter);
        command.Add("ordinary", NpgsqlDbType.Interval, ModerationRules.HandledWithin);
        var alerts = new List<(string Email, StaffAlert Alert)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            alerts.Add((reader.GetString(0),
                new StaffAlert(reader.GetInt32(1), reader.GetInt32(2), reader.GetInt32(3))));
        }

        return alerts;
    }
}
