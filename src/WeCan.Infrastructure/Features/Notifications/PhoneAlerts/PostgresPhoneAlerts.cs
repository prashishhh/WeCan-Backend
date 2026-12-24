using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Notifications.PhoneAlerts;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Notifications.Phones;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Notifications.PhoneAlerts;

/// <summary>The waiting alerts on the role of the notifications. Several servers may take from them at once.</summary>
internal sealed class PostgresPhoneAlerts(
    [FromKeyedServices(DependencyInjection.NotificationsDatabase)] NpgsqlDataSource dataSource) : IPhoneAlerts
{
    public async Task<IReadOnlyList<PhoneAlert>> TakeAsync(int most, DateTimeOffset now, DateTimeOffset until,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            WITH due AS (
                SELECT notification_id, installation_id FROM wecan.phone_alerts
                WHERE next_at <= @now
                ORDER BY next_at
                LIMIT @most
                FOR UPDATE SKIP LOCKED
            ), taken AS (
                UPDATE wecan.phone_alerts a SET next_at = @until, attempts = a.attempts + 1
                FROM due WHERE a.notification_id = due.notification_id AND a.installation_id = due.installation_id
                RETURNING a.notification_id, a.user_id, a.installation_id, a.attempts
            )
            SELECT t.notification_id, t.installation_id, d.registration_id, d.language, n.kind, n.subject_id,
                   n.created_at, t.attempts,
                   n.read_at IS NULL AND wecan.can_use_discovery(t.user_id)
                       AND (n.actor_id IS NULL OR wecan.may_interact(t.user_id, n.actor_id))
                       AND d.session_id IS NOT NULL
                       AND wecan.is_signed_in(t.user_id, d.session_id, @now, @idle),
                   s.messages, s.requests, s.invitations, s.answers, s.changes, s.reminders
            FROM taken t
            JOIN wecan.notifications n ON n.id = t.notification_id
            JOIN wecan.push_devices d ON d.user_id = t.user_id AND d.installation_id = t.installation_id
            LEFT JOIN wecan.notification_settings s ON s.user_id = t.user_id
            """);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("until", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(until));
        command.Add("most", NpgsqlDbType.Integer, most);
        command.Add("idle", NpgsqlDbType.Interval, DeviceSessions.IdleLifetime);
        var alerts = new List<PhoneAlert>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            alerts.Add(new PhoneAlert(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2),
                (AlertLanguage)reader.GetInt16(3), (NotificationKind)reader.GetInt16(4), reader.GetGuid(5),
                await reader.GetFieldValueAsync<DateTimeOffset>(6, cancellationToken), reader.GetInt16(7),
                await PostgresPhones.ReadSettingsAsync(reader, 9, cancellationToken), reader.GetBoolean(8)));
        }

        return alerts;
    }

    /// <remarks>
    /// A phone is forgotten only while it still has the registration that failed, so one that registered again meanwhile
    /// stays.
    /// </remarks>
    public async Task SettleAsync(IReadOnlyCollection<SettledAlert> alerts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(alerts);
        var over = alerts.Where(item => item.Fate == AlertFate.Over).Select(item => item.Alert).ToArray();
        var again = alerts.Where(item => item.Fate == AlertFate.TryAgain).ToArray();
        var gone = alerts.Where(item => item.Fate == AlertFate.PhoneGone).Select(item => item.Alert).ToArray();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        if (over.Length > 0)
        {
            await using var command = new NpgsqlCommand("""
                DELETE FROM wecan.phone_alerts a USING unnest(@notifications, @installations) o(notification, installation)
                WHERE a.notification_id = o.notification AND a.installation_id = o.installation
                """, connection);
            AddKeys(command, over);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (again.Length > 0)
        {
            await using var command = new NpgsqlCommand("""
                UPDATE wecan.phone_alerts a SET next_at = o.at + random() * interval '15 seconds'
                FROM unnest(@notifications, @installations, @times) o(notification, installation, at)
                WHERE a.notification_id = o.notification AND a.installation_id = o.installation
                """, connection);
            AddKeys(command, [.. again.Select(item => item.Alert)]);
            command.Add("times", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz,
                again.Select(item => RegistrationSql.Truncate(item.NextAt!.Value)).ToArray());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (gone.Length > 0)
        {
            await using var command = new NpgsqlCommand(
                "DELETE FROM wecan.push_devices WHERE registration_id = ANY (@registrations)", connection);
            command.Add("registrations", NpgsqlDbType.Array | NpgsqlDbType.Text,
                gone.Select(item => item.RegistrationId).Distinct(StringComparer.Ordinal).ToArray());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static void AddKeys(NpgsqlCommand command, PhoneAlert[] alerts)
    {
        command.Add("notifications", NpgsqlDbType.Array | NpgsqlDbType.Uuid,
            alerts.Select(item => item.NotificationId).ToArray());
        command.Add("installations", NpgsqlDbType.Array | NpgsqlDbType.Uuid,
            alerts.Select(item => item.InstallationId).ToArray());
    }
}
