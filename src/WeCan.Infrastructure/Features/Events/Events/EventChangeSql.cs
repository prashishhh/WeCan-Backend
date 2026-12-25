using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Events.Events;
using WeCan.Domain.Features.Events;
using WeCan.Domain.Features.Safety;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Events.Events;

/// <summary>The part of a published event that only staff change (decision C47), and what they read about it.</summary>
internal static class EventChangeSql
{
    /// <summary>
    /// The copy that staff decide about, of a version <c>v</c> of the event <c>e</c>. Its names are the members of the
    /// application's <c>CheckedContent</c>. A venue without a place is an address that nobody verified.
    /// </summary>
    public const string Copy = """
        jsonb_build_object(
            'title', v.title, 'description', v.description, 'category', k.name_en,
            'area', concat_ws(', ', z.name_en, z.district_en), 'visibility', @visibilities[e.visibility],
            'startsAt', e.starts_at, 'endsAt', e.ends_at, 'timeZone', e.time_zone, 'venue', v.venue,
            'place', (SELECT p.label FROM wecan.plan_place(v.place_id) p), 'onlineLink', v.online_link,
            'capacity', e.capacity)
        """;

    /// <summary>The names in <see cref="Copy"/>, after a version <c>v</c>.</summary>
    public const string CopyJoins = """
        JOIN wecan.activity_categories k ON k.code = v.category_code
        JOIN wecan.area_choices z ON z.code = v.area_code
        """;

    /// <summary>The codes of the visibilities, for <see cref="Copy"/>.</summary>
    public static void AddVisibilities(NpgsqlCommand command) => command.Add("visibilities",
        NpgsqlDbType.Array | NpgsqlDbType.Text, Enum.GetValues<EventVisibility>().Select(EventCodes.Code).ToArray());

    /// <summary>
    /// Splits a change of a published event. Returns what applies at once: everything but the text, the link and another
    /// venue, which stay as staff approved them. Something waits when the result differs from the plan.
    /// </summary>
    public static async Task<EventPlan> AtOnceAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid eventId, EventPlan plan, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT title, description, category_code, area_code, venue, place_id, online_link, checked_venue
            FROM wecan.events WHERE id = @id
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, eventId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        var place = await reader.IsDBNullAsync(5, cancellationToken) ? (Guid?)null : reader.GetGuid(5);
        // Leaving out the place is no move while the text stays. The app cannot name one that is not listed any more.
        var staysThere = plan.AreaCode == reader.GetString(3) && (plan.PlaceId is null || plan.PlaceId == place)
            && VenueCorrection.Is(Text(7), plan.Venue);
        return plan with
        {
            Title = reader.GetString(0),
            Description = reader.GetString(1),
            CategoryCode = reader.GetString(2),
            AreaCode = reader.GetString(3),
            Venue = staysThere ? plan.Venue : Text(4),
            PlaceId = staysThere ? plan.PlaceId : place,
            OnlineLink = OnlineLink.TryCreate(Text(6))
        };

        string? Text(int column) => reader.IsDBNull(column) ? null : reader.GetString(column);
    }

    /// <summary>Sends the new version to staff, beside the one that others see.</summary>
    public static async Task ProposeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid eventId,
        EventPlan plan, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            WITH versions AS (
                SELECT false AS is_new, title, description, category_code, area_code, venue, place_id, online_link
                FROM wecan.events WHERE id = @id
                UNION ALL
                SELECT true, @title, @description, @category, @area, @venue, @place, @link
            ), copies AS (
                SELECT v.is_new, {Copy} AS copy
                FROM wecan.events e CROSS JOIN versions v
                {CopyJoins}
                WHERE e.id = @id
            )
            SELECT wecan.propose_change({(short)ReportTarget.Event}::smallint, e.id, e.organizer_id,
                jsonb_build_object('title', @title, 'description', @description, 'category', @category,
                                   'areaCode', @area, 'venue', @venue, 'placeId', @place, 'onlineLink', @link),
                (SELECT copy FROM copies WHERE is_new), (SELECT copy FROM copies WHERE NOT is_new), @now)
            FROM wecan.events e WHERE e.id = @id
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, eventId);
        command.Add("title", NpgsqlDbType.Text, plan.Title);
        command.Add("description", NpgsqlDbType.Text, plan.Description);
        command.Add("category", NpgsqlDbType.Text, plan.CategoryCode);
        command.Add("area", NpgsqlDbType.Text, plan.AreaCode);
        command.Add("venue", NpgsqlDbType.Text, (object?)plan.Venue ?? DBNull.Value);
        command.Add("place", NpgsqlDbType.Uuid, (object?)plan.PlaceId ?? DBNull.Value);
        command.Add("link", NpgsqlDbType.Text, (object?)plan.OnlineLink?.Value ?? DBNull.Value);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        AddVisibilities(command);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
