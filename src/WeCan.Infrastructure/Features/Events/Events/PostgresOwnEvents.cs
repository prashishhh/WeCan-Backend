using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Discovery.OwnItems;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Events;
using WeCan.Domain.Features.Discovery;
using WeCan.Infrastructure.Features.Discovery.OwnItems;

namespace WeCan.Infrastructure.Features.Events.Events;

/// <summary>What a person organizes or registered for. A cancelled draft is not listed.</summary>
internal sealed class PostgresOwnEvents(
    [FromKeyedServices(DependencyInjection.EventsDatabase)] NpgsqlDataSource dataSource,
    IPhotoStorage storage) : IOwnItems
{
    // The time counts, also when the job that completes an event is late.
    private const string Over = "(e.state > 3 OR (e.state = 3 AND e.ends_at <= @now))";

    private static readonly OwnItemSql.Source Source = new($"""
        SELECT e.id, e.title, e.area_code, e.starts_at, e.ends_at, e.time_zone,
               CASE WHEN {Over} THEN greatest(e.state, 4::smallint) ELSE e.state END AS state,
               CASE WHEN e.organizer_id = @user THEN 0::smallint ELSE 1::smallint END AS mine,
               NULL::int AS waiting, NULL::uuid AS listing_id, e.starts_at AS ordered_at,
               e.organizer_id AS person_id, {EventSql.Registered} AS going, e.capacity::int AS capacity,
               NULL::uuid AS conversation_id
        FROM wecan.events e
        LEFT JOIN wecan.event_registrations me ON me.event_id = e.id AND me.user_id = @user
        WHERE e.id IN (SELECT o.id FROM wecan.events o WHERE o.organizer_id = @user
                       UNION ALL
                       SELECT r.event_id FROM wecan.event_registrations r WHERE r.user_id = @user AND r.state = 1)
          AND {Over} = @past AND (e.state < 5 OR e.published_at IS NOT NULL) AND {EventSql.Visible}
        """,
        state => EventCodes.Code((EventState)state),
        mine => mine is 0 ? "organizer" : "registered", SoonestFirst: true,
        WithPerson: (item, organizer) => item with { Organizer = organizer }, HasCover: true,
        HasSeats: true);

    public OwnItemType Type => OwnItemType.Event;

    public Task<Outcome<Page<OwnItem>>> ListAsync(Guid userId, bool past, bool needsAnswer, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        OwnItemSql.ListAsync(dataSource, storage, Source, userId, past, needsAnswer, page, now,
            cancellationToken);
}
