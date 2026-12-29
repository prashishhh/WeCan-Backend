using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Notifications.NotificationList;
using WeCan.Application.Features.Notifications.PhoneAlerts;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Plans;
using WeCan.Infrastructure.Features.Media;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Notifications.NotificationList;

/// <summary>Notifications on their own role, which reads the events and none of the records they refer to.</summary>
internal sealed class PostgresNotifications(
    [FromKeyedServices(DependencyInjection.NotificationsDatabase)] NpgsqlDataSource dataSource,
    IPhoneAlertSender phoneAlerts, IPhotoStorage storage) : INotifications
{
    // The first row says that the account may use Discovery and carries the unread count, also for an empty page. The
    // photo follows the rule of People, so somebody hidden is named without it.
    public async Task<NotificationPage?> ListAsync(Guid userId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand($"""
            SELECT unread.total, n.id, n.kind, n.actor_id, p.display_name, n.subject_id, n.created_at,
                   n.read_at IS NOT NULL, s.storage_key, n.changes
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            CROSS JOIN LATERAL (
                SELECT count(*)::int AS total FROM (
                    SELECT FROM wecan.notifications u
                    WHERE u.user_id = @user AND u.read_at IS NULL
                      AND (u.actor_id IS NULL OR wecan.may_interact(@user, u.actor_id))
                    LIMIT @shown) counted
            ) unread
            LEFT JOIN LATERAL (
                SELECT * FROM wecan.notifications i
                WHERE i.user_id = @user AND (i.actor_id IS NULL OR wecan.may_interact(@user, i.actor_id))
                  AND (@at::timestamptz IS NULL OR (i.created_at, i.id) < (@at, @after))
                ORDER BY i.created_at DESC, i.id DESC
                LIMIT @limit
            ) n ON true
            LEFT JOIN wecan.user_profiles p ON p.user_id = n.actor_id
            LEFT JOIN LATERAL ({ShownPhoto.MainOf("n.actor_id")}) s ON wecan.can_discover(@user, n.actor_id)
            ORDER BY n.created_at DESC, n.id DESC
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("shown", NpgsqlDbType.Integer, NotificationRules.UnreadShown);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        List<Notification>? items = null;
        var unread = 0;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items ??= [];
            unread = reader.GetInt32(0);
            if (!await reader.IsDBNullAsync(1, cancellationToken))
            {
                var actor = await reader.IsDBNullAsync(3, cancellationToken)
                    ? null
                    : new NotificationActor(reader.GetGuid(3), reader.GetString(4),
                        ShownPhoto.Read(reader, 8, storage));
                items.Add(new Notification(reader.GetGuid(1), (NotificationKind)reader.GetInt16(2), actor,
                    reader.GetGuid(5), await reader.GetFieldValueAsync<DateTimeOffset>(6, cancellationToken),
                    reader.GetBoolean(7))
                {
                    Changes = await reader.IsDBNullAsync(9, cancellationToken)
                        ? null
                        : (PlanChanges)reader.GetInt16(9)
                });
            }
        }

        return items is null
            ? null
            : new NotificationPage(page.ToPage(items, item => new PageCursor(item.At, item.Id)), unread);
    }

    public async Task<NotificationReading> MarkReadAsync(Guid userId, Guid notificationId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            WITH eligible AS (
                SELECT wecan.can_use_discovery(@user) AS yes
            ), marked AS (
                UPDATE wecan.notifications SET read_at = coalesce(read_at, @now)
                WHERE id = @id AND user_id = @user AND (SELECT yes FROM eligible)
                RETURNING id
            )
            SELECT (SELECT yes FROM eligible), EXISTS (SELECT FROM marked)
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("id", NpgsqlDbType.Uuid, notificationId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return !reader.GetBoolean(0) ? NotificationReading.NotEligible
            : reader.GetBoolean(1) ? NotificationReading.Done
            : NotificationReading.NotFound;
    }

    public async Task<bool> MarkAllReadAsync(Guid userId, DateTimeOffset until, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            WITH eligible AS (
                SELECT wecan.can_use_discovery(@user) AS yes
            ), marked AS (
                UPDATE wecan.notifications SET read_at = @now
                WHERE user_id = @user AND read_at IS NULL AND created_at <= @until
                  AND (actor_id IS NULL OR wecan.may_interact(@user, actor_id)) AND (SELECT yes FROM eligible)
            )
            SELECT yes FROM eligible
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("until", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(until).ToUniversalTime());
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <remarks>
    /// Events are handled in the order of their numbers, by one server at a time, so a withdrawal always comes after
    /// what it takes back. The events leave the outbox in the transaction that adds their notifications, with the alerts
    /// for the phones of the recipient. One that says what changed in a plan replaces the one before, and also names what
    /// that one said while it was unread.
    /// </remarks>
    public async Task<int> DispatchAsync(int most, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var turn = new NpgsqlCommand(
            "SELECT pg_try_advisory_xact_lock(hashtextextended('outbox', 0))", connection, transaction))
        {
            if (!(bool)(await turn.ExecuteScalarAsync(cancellationToken))!)
            {
                return 0;
            }
        }

        var events = await TakeEventsAsync(connection, transaction, most, cancellationToken);
        foreach (var item in events)
        {
            await using var command = new NpgsqlCommand(item.IsWithdrawal
                ? "DELETE FROM wecan.notifications WHERE subject_id = @subject AND kind = @kind AND user_id = @recipient"
                : """
                  WITH replaced AS (
                      DELETE FROM wecan.notifications
                      WHERE subject_id = @subject AND kind = @kind AND user_id = @recipient AND @changes IS NOT NULL
                      RETURNING changes, read_at
                  ), added AS (
                      INSERT INTO wecan.notifications (id, event_id, kind, user_id, actor_id, subject_id, created_at,
                                                       changes)
                      SELECT @id, @event, @kind, @recipient, @actor, @subject, @at,
                             @changes | coalesce((SELECT bit_or(changes) FROM replaced WHERE read_at IS NULL), 0::smallint)
                      ON CONFLICT (event_id) DO NOTHING
                      RETURNING id, user_id, created_at
                  )
                  INSERT INTO wecan.phone_alerts (notification_id, user_id, installation_id, next_at)
                  SELECT a.id, d.user_id, d.installation_id, a.created_at
                  FROM added a JOIN wecan.push_devices d ON d.user_id = a.user_id
                  WHERE @alert
                  """, connection, transaction);
            command.Add("kind", NpgsqlDbType.Smallint, item.Kind);
            command.Add("recipient", NpgsqlDbType.Uuid, item.RecipientId);
            command.Add("subject", NpgsqlDbType.Uuid, item.SubjectId);
            if (!item.IsWithdrawal)
            {
                command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
                command.Add("event", NpgsqlDbType.Bigint, item.Id);
                command.Add("actor", NpgsqlDbType.Uuid, (object?)item.ActorId ?? DBNull.Value);
                command.Add("at", NpgsqlDbType.TimestampTz, item.At);
                command.Add("changes", NpgsqlDbType.Smallint, (object?)item.Changes ?? DBNull.Value);
                command.Add("alert", NpgsqlDbType.Boolean,
                    phoneAlerts.IsAvailable && AlertRules.Group((NotificationKind)item.Kind) is not null);
            }

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (events.Count > 0)
        {
            await using var signal = new NpgsqlCommand("SELECT wecan.signal_live('notifications', NULL, @people)",
                connection, transaction);
            signal.Add("people", NpgsqlDbType.Array | NpgsqlDbType.Uuid,
                events.Select(item => item.RecipientId).Distinct().ToArray());
            await signal.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return events.Count;
    }

    public async Task<int> RemoveOlderAsync(DateTimeOffset before, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("DELETE FROM wecan.notifications WHERE created_at < @before");
        command.Add("before", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(before));
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private sealed record WaitingEvent(long Id, short Kind, Guid RecipientId, Guid? ActorId, Guid SubjectId,
        bool IsWithdrawal, DateTimeOffset At, short? Changes);

    private static async Task<List<WaitingEvent>> TakeEventsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, int most, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            WITH taken AS (
                DELETE FROM wecan.outbox_events
                WHERE id IN (SELECT id FROM wecan.outbox_events ORDER BY id LIMIT @most)
                RETURNING id, kind, recipient_id, actor_id, subject_id, is_withdrawal, created_at, changes
            )
            SELECT * FROM taken ORDER BY id
            """, connection, transaction);
        command.Add("most", NpgsqlDbType.Integer, most);
        var events = new List<WaitingEvent>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            events.Add(new WaitingEvent(reader.GetInt64(0), reader.GetInt16(1), reader.GetGuid(2),
                await reader.IsDBNullAsync(3, cancellationToken) ? null : reader.GetGuid(3), reader.GetGuid(4),
                reader.GetBoolean(5), await reader.GetFieldValueAsync<DateTimeOffset>(6, cancellationToken),
                await reader.IsDBNullAsync(7, cancellationToken) ? null : reader.GetInt16(7)));
        }

        return events;
    }
}
