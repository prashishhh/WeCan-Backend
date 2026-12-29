using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Notifications.PhoneAlerts;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Notifications.Phones;
using WeCan.Infrastructure.Features.Notifications.QuietTimes;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Notifications.PhoneAlerts;

/// <summary>The waiting alerts on the role of the notifications. Several servers may take from them at once.</summary>
internal sealed class PostgresPhoneAlerts(
    [FromKeyedServices(DependencyInjection.NotificationsDatabase)] NpgsqlDataSource dataSource) : IPhoneAlerts
{
    // The kinds whose record is an activity or an event that others joined.
    private static readonly short[] AboutPlans =
    [
        .. Enum.GetValues<NotificationKind>()
            .Where(kind => AlertRules.Group(kind) is AlertGroup.Changes or AlertGroup.Reminders)
            .Select(kind => (short)kind)
    ];

    public async Task<IReadOnlyList<PhoneAlert>> TakeAsync(int most, DateTimeOffset now, DateTimeOffset until,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            WITH due AS (
                SELECT notification_id, installation_id FROM wecan.phone_alerts
                WHERE next_at <= @now AND NOT is_held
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
                       AND NOT (n.kind = @message AND wecan.has_muted_chat(t.user_id, n.subject_id))
                       AND d.session_id IS NOT NULL
                       AND wecan.is_signed_in(t.user_id, d.session_id, @now, @idle),
                   s.messages, s.requests, s.invitations, s.answers, s.changes, s.reminders,
                   s.quiet_is_on, s.quiet_from, s.quiet_until, s.quiet_zone,
                   CASE WHEN n.kind = ANY (@plans) THEN wecan.plan_start(n.subject_id) END
            FROM taken t
            JOIN wecan.notifications n ON n.id = t.notification_id
            JOIN wecan.push_devices d ON d.user_id = t.user_id AND d.installation_id = t.installation_id
            LEFT JOIN wecan.notification_settings s ON s.user_id = t.user_id
            """);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("until", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(until));
        command.Add("most", NpgsqlDbType.Integer, most);
        command.Add("idle", NpgsqlDbType.Interval, DeviceSessions.IdleLifetime);
        command.Add("message", NpgsqlDbType.Smallint, (short)NotificationKind.MessageReceived);
        command.Add("plans", NpgsqlDbType.Array | NpgsqlDbType.Smallint, AboutPlans);
        var alerts = new List<PhoneAlert>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            alerts.Add(new PhoneAlert(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2),
                (AlertLanguage)reader.GetInt16(3), (NotificationKind)reader.GetInt16(4), reader.GetGuid(5),
                await reader.GetFieldValueAsync<DateTimeOffset>(6, cancellationToken), reader.GetInt16(7),
                await PostgresPhones.ReadSettingsAsync(reader, 9, cancellationToken), reader.GetBoolean(8),
                await ReadQuietAsync(reader, 15, cancellationToken),
                await reader.IsDBNullAsync(19, cancellationToken)
                    ? null : await reader.GetFieldValueAsync<DateTimeOffset>(19, cancellationToken)));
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
        var held = alerts.Where(item => item.Fate == AlertFate.Held).ToArray();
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

        if (held.Length > 0)
        {
            await using var command = new NpgsqlCommand("""
                UPDATE wecan.phone_alerts a SET is_held = true, attempts = 0, next_at = o.at
                FROM unnest(@notifications, @installations, @times) o(notification, installation, at)
                WHERE a.notification_id = o.notification AND a.installation_id = o.installation
                """, connection);
            AddKeys(command, [.. held.Select(item => item.Alert)]);
            command.Add("times", NpgsqlDbType.Array | NpgsqlDbType.TimestampTz,
                held.Select(item => RegistrationSql.Truncate(item.NextAt!.Value)).ToArray());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await ForgetAsync(connection, [.. gone.Select(item => item.RegistrationId)], cancellationToken);
    }

    /// <remarks>
    /// Two servers lock different phones. One that waited for the other finds the rows moved ahead and takes nothing.
    /// </remarks>
    public async Task<IReadOnlyList<HeldAlerts>> TakeHeldAsync(int most, DateTimeOffset now, DateTimeOffset until,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            WITH due AS (
                SELECT d.user_id, d.installation_id FROM wecan.push_devices d
                WHERE EXISTS (SELECT FROM wecan.phone_alerts a
                              WHERE a.user_id = d.user_id AND a.installation_id = d.installation_id
                                AND a.is_held AND a.next_at <= @now)
                LIMIT @most
                FOR UPDATE SKIP LOCKED
            ), taken AS (
                UPDATE wecan.phone_alerts a SET next_at = @until, attempts = a.attempts + 1
                FROM due WHERE a.user_id = due.user_id AND a.installation_id = due.installation_id
                    AND a.is_held AND a.next_at <= @now
                RETURNING a.notification_id, a.user_id, a.installation_id, a.attempts
            ), phones AS (
                SELECT t.user_id, t.installation_id, max(t.attempts) AS attempts,
                       coalesce(array_agg(DISTINCT n.kind) FILTER (
                           WHERE n.read_at IS NULL
                             AND (n.actor_id IS NULL OR wecan.may_interact(t.user_id, n.actor_id))
                             AND NOT (n.kind = @message AND wecan.has_muted_chat(t.user_id, n.subject_id))),
                           '{}') AS kinds
                FROM taken t JOIN wecan.notifications n ON n.id = t.notification_id
                GROUP BY t.user_id, t.installation_id
            )
            SELECT p.user_id, p.installation_id, d.registration_id, d.language, p.attempts,
                   CASE WHEN wecan.can_use_discovery(p.user_id) AND d.session_id IS NOT NULL
                             AND wecan.is_signed_in(p.user_id, d.session_id, @now, @idle)
                        THEN p.kinds ELSE '{}' END,
                   s.messages, s.requests, s.invitations, s.answers, s.changes, s.reminders,
                   s.quiet_is_on, s.quiet_from, s.quiet_until, s.quiet_zone
            FROM phones p
            JOIN wecan.push_devices d ON d.user_id = p.user_id AND d.installation_id = p.installation_id
            LEFT JOIN wecan.notification_settings s ON s.user_id = p.user_id
            """);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("until", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(until));
        command.Add("most", NpgsqlDbType.Integer, most);
        command.Add("idle", NpgsqlDbType.Interval, DeviceSessions.IdleLifetime);
        command.Add("message", NpgsqlDbType.Smallint, (short)NotificationKind.MessageReceived);
        var phones = new List<HeldAlerts>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var kinds = await reader.GetFieldValueAsync<short[]>(5, cancellationToken);
            phones.Add(new HeldAlerts(reader.GetGuid(0), reader.GetGuid(1), reader.GetString(2),
                (AlertLanguage)reader.GetInt16(3), await PostgresPhones.ReadSettingsAsync(reader, 6, cancellationToken),
                await ReadQuietAsync(reader, 12, cancellationToken), [.. kinds.Select(kind => (NotificationKind)kind)],
                reader.GetInt16(4)));
        }

        return phones;
    }

    /// <remarks>Only what was taken is over. An alert held back since then has a time of its own and stays.</remarks>
    public async Task SettleHeldAsync(IReadOnlyCollection<SettledHeldAlerts> phones,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(phones);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        foreach (var (phone, fate, nextAt) in phones.Where(item => item.Fate != AlertFate.PhoneGone))
        {
            await using var command = new NpgsqlCommand(fate == AlertFate.Over
                ? """
                  DELETE FROM wecan.phone_alerts
                  WHERE user_id = @user AND installation_id = @installation AND is_held AND attempts > 0
                  """
                : """
                  UPDATE wecan.phone_alerts SET next_at = @next, attempts = CASE WHEN @anew THEN 0 ELSE attempts END
                  WHERE user_id = @user AND installation_id = @installation AND is_held AND attempts > 0
                  """, connection);
            command.Add("user", NpgsqlDbType.Uuid, phone.UserId);
            command.Add("installation", NpgsqlDbType.Uuid, phone.InstallationId);
            if (fate != AlertFate.Over)
            {
                command.Add("next", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(nextAt!.Value));
                command.Add("anew", NpgsqlDbType.Boolean, fate == AlertFate.Held);
            }

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await ForgetAsync(connection,
            [.. phones.Where(item => item.Fate == AlertFate.PhoneGone).Select(item => item.Phone.RegistrationId)],
            cancellationToken);
    }

    // Removes phones that the push service no longer knows, with everything that waits for them.
    private static async Task ForgetAsync(NpgsqlConnection connection, string[] registrations,
        CancellationToken cancellationToken)
    {
        if (registrations.Length == 0)
        {
            return;
        }

        await using var command = new NpgsqlCommand(
            "DELETE FROM wecan.push_devices WHERE registration_id = ANY (@registrations)", connection);
        command.Add("registrations", NpgsqlDbType.Array | NpgsqlDbType.Text,
            registrations.Distinct(StringComparer.Ordinal).ToArray());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // The hours from the switch before their three columns on, or null while they are off.
    private static async Task<QuietHours?> ReadQuietAsync(NpgsqlDataReader reader, int first,
        CancellationToken cancellationToken) =>
        await reader.IsDBNullAsync(first, cancellationToken) || !reader.GetBoolean(first)
            ? null : await PostgresQuietTimes.ReadHoursAsync(reader, first + 1, cancellationToken);

    private static void AddKeys(NpgsqlCommand command, PhoneAlert[] alerts)
    {
        command.Add("notifications", NpgsqlDbType.Array | NpgsqlDbType.Uuid,
            alerts.Select(item => item.NotificationId).ToArray());
        command.Add("installations", NpgsqlDbType.Array | NpgsqlDbType.Uuid,
            alerts.Select(item => item.InstallationId).ToArray());
    }
}
