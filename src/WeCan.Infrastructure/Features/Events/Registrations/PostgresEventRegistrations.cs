using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Events.Registrations;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Events;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Events.Registrations;

/// <summary>The people who come to an event, on the role of Events.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the other account, the pair, the event, then the
/// registration.
/// </remarks>
internal sealed class PostgresEventRegistrations(
    [FromKeyedServices(DependencyInjection.EventsDatabase)] NpgsqlDataSource dataSource) : IEventRegistrations
{
    private const short Confirmed = 1;
    private const short GivenBack = 2;
    private const short Removed = 3;

    public async Task<Refusal?> RegisterAsync(Guid userId, Guid eventId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, userId, needsPhoto: true,
            cancellationToken);
        if (missing.Count > 0)
        {
            return new Refusal.Incomplete(missing);
        }

        if (await EventSql.FindOrganizerAsync(connection, transaction, eventId, cancellationToken) is not { } organizer)
        {
            return new Refusal.NotFound();
        }

        if (organizer != userId)
        {
            await DiscoveryAccountSql.LockPairAsync(connection, transaction, userId, organizer, cancellationToken);
        }

        if (await EventSql.LockAsync(connection, transaction, eventId, cancellationToken) is not { } item
            || !await SeesAsync(connection, transaction, userId, eventId, now, cancellationToken))
        {
            return new Refusal.NotFound();
        }

        if (organizer == userId)
        {
            return new Refusal.Conflict(EventConflicts.OwnEvent);
        }

        var state = await FindAsync(connection, transaction, eventId, userId, cancellationToken);
        if (state == Confirmed)
        {
            return null;
        }

        // The organizer's word stands, and the person learns no reason.
        if (state == Removed || item.State is not EventState.Published || item.RegistrationEndsAt <= now)
        {
            return new Refusal.Conflict(EventConflicts.RegistrationClosed);
        }

        if (item.IsFull)
        {
            return new Refusal.Conflict(EventConflicts.Full);
        }

        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.event_registrations (event_id, user_id, state, registered_at)
            VALUES (@event, @user, @state, @now)
            ON CONFLICT (event_id, user_id) DO UPDATE SET state = @state, registered_at = @now, closed_at = NULL
            """, connection, transaction))
        {
            command.Add("event", NpgsqlDbType.Uuid, eventId);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("state", NpgsqlDbType.Smallint, Confirmed);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await Outbox.AddAsync(connection, transaction, NotificationKind.EventRegistered, userId, actorId: null, eventId,
            now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Refusal?> UnregisterAsync(Guid userId, Guid eventId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        if (await EventSql.LockAsync(connection, transaction, eventId, cancellationToken) is not { } item
            || await FindAsync(connection, transaction, eventId, userId, cancellationToken) is not { } state
            || state == Removed)
        {
            return new Refusal.NotFound();
        }

        if (state == GivenBack)
        {
            return null;
        }

        if (item.IsOver(now))
        {
            return new Refusal.Conflict(EventConflicts.Closed);
        }

        await CloseAsync(connection, transaction, eventId, userId, GivenBack, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Refusal?> RemoveAsync(Guid userId, Guid eventId, Guid otherId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await DiscoveryAccountSql.HoldAccountAsync(connection, transaction, otherId, cancellationToken);
        if (await EventSql.LockAsync(connection, transaction, eventId, cancellationToken) is not { } item
            || item.OrganizerId != userId
            || await FindAsync(connection, transaction, eventId, otherId, cancellationToken) is not { } state
            || state == GivenBack)
        {
            return new Refusal.NotFound();
        }

        if (state == Removed)
        {
            return null;
        }

        if (item.IsOver(now))
        {
            return new Refusal.Conflict(EventConflicts.Closed);
        }

        await CloseAsync(connection, transaction, eventId, otherId, Removed, now, cancellationToken);
        await Outbox.AddAsync(connection, transaction, NotificationKind.EventRegistrationRemoved, otherId,
            actorId: null, eventId, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    // The first row says that the account may use Discovery and whether the caller organizes the event, so an empty list
    // and a refusal differ.
    public async Task<Outcome<Page<EventRegistration>>> ListAsync(Guid userId, Guid eventId, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand("""
            SELECT allowed.may_see, f.user_id, n.display_name, f.registered_at
            FROM (SELECT EXISTS (SELECT FROM wecan.events
                                 WHERE id = @event AND organizer_id = @user AND removed_at IS NULL) AS may_see
                  WHERE wecan.can_use_discovery(@user)) allowed
            LEFT JOIN LATERAL (
                SELECT r.user_id, r.registered_at FROM wecan.event_registrations r
                WHERE r.event_id = @event AND r.state = 1
                  AND (@at::timestamptz IS NULL OR (r.registered_at, r.user_id) < (@at, @after))
                ORDER BY r.registered_at DESC, r.user_id DESC
                LIMIT @limit
            ) f ON allowed.may_see
            LEFT JOIN wecan.user_profiles n ON n.user_id = f.user_id
            ORDER BY f.registered_at DESC, f.user_id DESC
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("event", NpgsqlDbType.Uuid, eventId);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        List<EventRegistration>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!reader.GetBoolean(0))
            {
                return new Outcome<Page<EventRegistration>>.Refused(new Refusal.NotFound());
            }

            items ??= [];
            if (!await reader.IsDBNullAsync(1, cancellationToken))
            {
                items.Add(new EventRegistration(reader.GetGuid(1), reader.GetString(2),
                    await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken)));
            }
        }

        return items is null
            ? new Outcome<Page<EventRegistration>>.Refused(new Refusal.NotEligible())
            : new Outcome<Page<EventRegistration>>.Done(
                page.ToPage(items, item => new PageCursor(item.RegisteredAt, item.UserId)));
    }

    private static async Task<bool> SeesAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        Guid eventId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT EXISTS (SELECT FROM wecan.events e
                           LEFT JOIN wecan.event_registrations me ON me.event_id = e.id AND me.user_id = @user
                           WHERE e.id = @id AND {EventSql.Visible})
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("id", NpgsqlDbType.Uuid, eventId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<short?> FindAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid eventId, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT state FROM wecan.event_registrations WHERE event_id = @event AND user_id = @user", connection,
            transaction);
        command.Add("event", NpgsqlDbType.Uuid, eventId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return await command.ExecuteScalarAsync(cancellationToken) as short?;
    }

    // Frees the seat and takes back what the person heard as somebody who comes.
    private static async Task CloseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid eventId,
        Guid userId, short state, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.event_registrations SET state = @state, closed_at = greatest(@now, registered_at)
            WHERE event_id = @event AND user_id = @user
            """, connection, transaction))
        {
            command.Add("event", NpgsqlDbType.Uuid, eventId);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("state", NpgsqlDbType.Smallint, state);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var kind in new[]
                 {
                     NotificationKind.EventRegistered, NotificationKind.EventChanged, NotificationKind.EventUpdated,
                     NotificationKind.EventReminder
                 })
        {
            await Outbox.WithdrawAsync(connection, transaction, kind, userId, eventId, now, cancellationToken);
        }
    }
}
