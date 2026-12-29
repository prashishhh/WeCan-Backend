using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Events;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Plans;
using WeCan.Infrastructure.Features.Media;
using WeCan.Infrastructure.Features.Media.Covers;
using WeCan.Infrastructure.Features.Plans;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Profiles.ChoiceLists;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Events;

/// <summary>The parts of the queries that events, registrations and updates share.</summary>
internal static class EventSql
{
    /// <summary>
    /// Whether <c>@user</c> may see the event <c>e</c>, whose registration is <c>me</c>. The organizer and registered people
    /// always may, also when it is over. Others may while it is coming or running, when it is public or they are in its
    /// community, and no block stands between them and the organizer.
    /// </summary>
    public const string Visible = """
        (e.removed_at IS NULL
         AND (e.organizer_id = @user OR me.state = 1
              OR (e.state = 3 AND e.ends_at > @now
                  AND (e.visibility = 1
                       OR EXISTS (SELECT FROM wecan.community_link(@user, e.organizer_id, e.community_id) l
                                  WHERE l.is_member))
                  AND wecan.may_interact(@user, e.organizer_id))))
        """;

    /// <summary>How many people have a seat at the event <c>e</c>.</summary>
    public const string Registered =
        "(SELECT count(*)::int FROM wecan.event_registrations r WHERE r.event_id = e.id AND r.state = 1)";

    /// <summary>
    /// Whether registering for the event <c>e</c> would be answered with a seat, by the rules of <c>RegisterForEvent</c>. It
    /// answers for somebody who may see it.
    /// </summary>
    private const string CanRegister = $"""
        (e.state = 3 AND coalesce(e.registration_ends_at, e.starts_at) > @now AND e.organizer_id <> @user
         AND (me.state IS NULL OR me.state = 2) AND {Registered} < e.capacity)
        """;

    /// <summary>The columns <see cref="ReadCard"/> expects, from <see cref="CardJoins"/>.</summary>
    public static readonly string CardColumns = $"""
        e.id, e.title, c.code, c.name_en, c.name_ne, e.starts_at, e.ends_at, e.time_zone, e.online_link IS NOT NULL,
        e.capacity, {Registered},
        coalesce(e.registration_ends_at, e.starts_at), e.visibility, e.state, coalesce(me.state = 1, false),
        e.organizer_id = @user, b.id, b.name, {GroupPersonSql.Columns("e.organizer_id")},
        {AreaRow.Columns.Replace("a.", "z.", StringComparison.Ordinal)},
        ({CoverSql.ShownOf("e.id")}), {CanRegister}
        """;

    /// <summary>How many columns a card has.</summary>
    public const int CardWidth = 32;

    /// <summary>The joins of a card, after an event <c>e</c>.</summary>
    public static readonly string CardJoins = $"""
        LEFT JOIN wecan.event_registrations me ON me.event_id = e.id AND me.user_id = @user
        LEFT JOIN wecan.activity_categories c ON c.code = e.category_code
        LEFT JOIN wecan.area_choices z ON z.code = e.area_code
        LEFT JOIN LATERAL wecan.community_link(@user, e.organizer_id, e.community_id) b ON e.community_id IS NOT NULL
        {GroupPersonSql.Joins("e.organizer_id")}
        """;

    /// <summary>Reads a card whose columns start at the first one.</summary>
    public static EventCard ReadCard(NpgsqlDataReader reader, IPhotoStorage storage) => new(reader.GetGuid(0),
        reader.GetString(1), new Choice(reader.GetString(2), reader.GetString(3), reader.GetString(4)),
        AreaRow.Read(reader, 22), reader.GetFieldValue<DateTimeOffset>(5), reader.GetFieldValue<DateTimeOffset>(6),
        reader.GetString(7), GroupPersonSql.Read(reader, 18, storage), reader.GetBoolean(8), reader.GetInt16(9),
        reader.GetInt32(10), reader.GetFieldValue<DateTimeOffset>(11), (EventVisibility)reader.GetInt16(12),
        (EventState)reader.GetInt16(13), reader.GetBoolean(14), reader.GetBoolean(15),
        reader.IsDBNull(16) ? null : new PlanCommunity(reader.GetGuid(16), reader.GetString(17)),
        ShownPhoto.Read(reader, CardWidth - 2, storage))
    {
        CanRegister = reader.GetBoolean(CardWidth - 1)
    };

    /// <summary>
    /// Keeps the accounts of the organizer and the registered people from changing, in one order, before the event is
    /// locked. All of them may be told something.
    /// </summary>
    public static async Task HoldPeopleAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid eventId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT wecan.hold_account(p.id)
            FROM (SELECT organizer_id AS id FROM wecan.events WHERE id = @id
                  UNION SELECT user_id FROM wecan.event_registrations WHERE event_id = @id AND state = 1
                  ORDER BY id) p
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, eventId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>An event under a lock that lets its changes take turns.</summary>
    public sealed record LockedEvent(Guid OrganizerId, EventState State, DateTimeOffset StartsAt, DateTimeOffset EndsAt,
        DateTimeOffset RegistrationEndsAt, int Capacity, int Registered, Guid? CommunityId, bool WasPublished,
        DateTimeOffset? ClosedAt, PlanPlace Place)
    {
        /// <summary>Whether no seat is left.</summary>
        public bool IsFull => Registered >= Capacity;

        /// <summary>Whether it is over or cancelled. The time counts, also when the job that completes it is late.</summary>
        public bool IsOver(DateTimeOffset now) =>
            State > EventState.Published || (State is EventState.Published && EndsAt <= now);
    }

    /// <summary>Locks an event and reads it again under the lock. Returns null when there is none or staff removed it.</summary>
    public static async Task<LockedEvent?> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid eventId, CancellationToken cancellationToken)
    {
        await using (var turn = new NpgsqlCommand("SELECT FROM wecan.events WHERE id = @id FOR UPDATE", connection,
            transaction))
        {
            turn.Add("id", NpgsqlDbType.Uuid, eventId);
            await turn.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var command = new NpgsqlCommand("""
            SELECT e.organizer_id, e.state, e.starts_at, e.ends_at, coalesce(e.registration_ends_at, e.starts_at),
                   e.capacity, (SELECT count(*)::int FROM wecan.event_registrations WHERE event_id = e.id AND state = 1),
                   e.community_id, e.published_at IS NOT NULL, e.closed_at, e.place_id, e.area_code
            FROM wecan.events e WHERE e.id = @id AND e.removed_at IS NULL
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, eventId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new LockedEvent(reader.GetGuid(0), (EventState)reader.GetInt16(1),
                await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken), reader.GetInt16(5),
                reader.GetInt32(6), await reader.IsDBNullAsync(7, cancellationToken) ? null : reader.GetGuid(7),
                reader.GetBoolean(8), await reader.IsDBNullAsync(9, cancellationToken)
                    ? null : await reader.GetFieldValueAsync<DateTimeOffset>(9, cancellationToken),
                new PlanPlace(await reader.IsDBNullAsync(10, cancellationToken) ? null : reader.GetGuid(10),
                    reader.GetString(11)))
            : null;
    }

    /// <summary>Who organizes an event, before anything is locked, or null when there is none.</summary>
    public static async Task<Guid?> FindOrganizerAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid eventId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT organizer_id FROM wecan.events WHERE id = @id", connection,
            transaction);
        command.Add("id", NpgsqlDbType.Uuid, eventId);
        return await command.ExecuteScalarAsync(cancellationToken) as Guid?;
    }

    /// <summary>Completes or cancels an event with everything that belongs to it.</summary>
    public static async Task CloseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid eventId,
        EventState state, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.close_event(@id, @state, @at)", connection,
            transaction);
        command.Add("id", NpgsqlDbType.Uuid, eventId);
        command.Add("state", NpgsqlDbType.Smallint, (short)state);
        command.Add("at", NpgsqlDbType.TimestampTz, at);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Tells everyone registered something about the event. An earlier notification of the same kind is replaced. With
    /// <paramref name="changes"/>, the new one also names what an unread earlier one did. It names nobody, so it also
    /// reaches a person who is blocked by the organizer and still has a seat.
    /// </summary>
    public static async Task TellRegisteredAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid eventId, NotificationKind kind, bool alsoOrganizer, DateTimeOffset now, CancellationToken cancellationToken,
        PlanChanges changes = PlanChanges.None)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at, changes)
            SELECT @kind, p.id, @id, w.is_withdrawal, @now, @changes
            FROM (SELECT user_id AS id FROM wecan.event_registrations WHERE event_id = @id AND state = 1
                  UNION ALL SELECT organizer_id FROM wecan.events WHERE id = @id AND @organizer) p
            CROSS JOIN (VALUES (true), (false)) w(is_withdrawal)
            WHERE @changes IS NULL OR NOT w.is_withdrawal
            ORDER BY w.is_withdrawal DESC, p.id
            """, connection, transaction);
        command.Add("kind", NpgsqlDbType.Smallint, (short)kind);
        command.Add("id", NpgsqlDbType.Uuid, eventId);
        command.Add("organizer", NpgsqlDbType.Boolean, alsoOrganizer);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("changes", NpgsqlDbType.Smallint,
            changes is PlanChanges.None ? DBNull.Value : (short)changes);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
