using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Events.Updates;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Events;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Events.Updates;

/// <summary>The updates of organizers, on the role of Events.</summary>
/// <remarks>Locks are always taken in the same order: the caller's account, the registered people, then the event.</remarks>
internal sealed class PostgresEventUpdates(
    [FromKeyedServices(DependencyInjection.EventsDatabase)] NpgsqlDataSource dataSource) : IEventUpdates
{
    public async Task<Outcome<Guid>> SendAsync(Guid userId, Guid eventId, Guid clientId, string text,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return Refused(new Refusal.NotEligible());
        }

        // The lock also lets the updates of one event take turns, so several at once cannot pass the limit.
        await EventSql.HoldPeopleAsync(connection, transaction, eventId, cancellationToken);
        if (await EventSql.LockAsync(connection, transaction, eventId, cancellationToken) is not { } item
            || item.OrganizerId != userId)
        {
            return Refused(new Refusal.NotFound());
        }

        if (await FindSentAsync(connection, transaction, eventId, clientId, cancellationToken) is { } sent)
        {
            return new Outcome<Guid>.Done(sent);
        }

        if (!item.WasPublished)
        {
            return Refused(new Refusal.Conflict(EventConflicts.NotPublished));
        }

        if ((item.ClosedAt ?? item.EndsAt) + EventRules.UpdatesStayOpen <= now)
        {
            return Refused(new Refusal.Conflict(EventConflicts.Closed));
        }

        if (await LimitEndsAsync(connection, transaction, eventId, now, cancellationToken) is { } ends)
        {
            return Refused(new Refusal.LimitReached(ends - now));
        }

        var id = Guid.CreateVersion7();
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.event_updates (id, event_id, client_id, text, created_at)
            VALUES (@id, @event, @client, @text, @now)
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, id);
            command.Add("event", NpgsqlDbType.Uuid, eventId);
            command.Add("client", NpgsqlDbType.Uuid, clientId);
            command.Add("text", NpgsqlDbType.Text, text);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await EventSql.TellRegisteredAsync(connection, transaction, eventId, NotificationKind.EventUpdated,
            alsoOrganizer: false, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new Outcome<Guid>.Done(id);
    }

    // The first row says that the account may use Discovery and whether the caller reads the updates, so an empty list and a
    // refusal differ.
    public async Task<Outcome<Page<EventUpdate>>> ListAsync(Guid userId, Guid eventId, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand("""
            SELECT allowed.may_see, f.id, f.text, f.created_at
            FROM (SELECT EXISTS (
                      SELECT FROM wecan.events e
                      WHERE e.id = @event AND e.removed_at IS NULL
                        AND (e.organizer_id = @user
                             OR EXISTS (SELECT FROM wecan.event_registrations r
                                        WHERE r.event_id = e.id AND r.user_id = @user AND r.state = 1))) AS may_see
                  WHERE wecan.can_use_discovery(@user)) allowed
            LEFT JOIN LATERAL (
                SELECT u.id, u.text, u.created_at FROM wecan.event_updates u
                WHERE u.event_id = @event AND (@at::timestamptz IS NULL OR (u.created_at, u.id) < (@at, @after))
                ORDER BY u.created_at DESC, u.id DESC
                LIMIT @limit
            ) f ON allowed.may_see
            ORDER BY f.created_at DESC, f.id DESC
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("event", NpgsqlDbType.Uuid, eventId);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        List<EventUpdate>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!reader.GetBoolean(0))
            {
                return new Outcome<Page<EventUpdate>>.Refused(new Refusal.NotFound());
            }

            items ??= [];
            if (!await reader.IsDBNullAsync(1, cancellationToken))
            {
                items.Add(new EventUpdate(reader.GetGuid(1), reader.GetString(2),
                    await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken)));
            }
        }

        return items is null
            ? new Outcome<Page<EventUpdate>>.Refused(new Refusal.NotEligible())
            : new Outcome<Page<EventUpdate>>.Done(page.ToPage(items, item => new PageCursor(item.SentAt, item.Id)));
    }

    private static Outcome<Guid>.Refused Refused(Refusal reason) => new(reason);

    private static async Task<Guid?> FindSentAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid eventId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT id FROM wecan.event_updates WHERE event_id = @event AND client_id = @client", connection, transaction);
        command.Add("event", NpgsqlDbType.Uuid, eventId);
        command.Add("client", NpgsqlDbType.Uuid, clientId);
        return await command.ExecuteScalarAsync(cancellationToken) as Guid?;
    }

    // The limit is reached while its last allowed update is younger than the window, and ends when that one leaves it.
    private static async Task<DateTimeOffset?> LimitEndsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid eventId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT created_at + @window FROM wecan.event_updates WHERE event_id = @event AND created_at > @now - @window
            ORDER BY created_at DESC OFFSET @before LIMIT 1
            """, connection, transaction);
        command.Add("event", NpgsqlDbType.Uuid, eventId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("window", NpgsqlDbType.Interval, EventRules.Window);
        command.Add("before", NpgsqlDbType.Integer, EventRules.UpdatesPerWindow - 1);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken)
            : null;
    }
}
