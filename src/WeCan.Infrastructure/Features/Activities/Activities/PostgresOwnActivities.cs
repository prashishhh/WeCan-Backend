using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Discovery.OwnItems;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Activities;
using WeCan.Domain.Features.Discovery;
using WeCan.Infrastructure.Features.Discovery.OwnItems;

namespace WeCan.Infrastructure.Features.Activities.Activities;

/// <summary>What a person hosts, joined, asked to join or is invited to. A cancelled draft is not listed.</summary>
internal sealed class PostgresOwnActivities(
    [FromKeyedServices(DependencyInjection.ActivitiesDatabase)] NpgsqlDataSource dataSource,
    IPhotoStorage storage) : IOwnItems
{
    // The time counts, also when the job that completes an activity is late.
    private const string Over = "(a.state > 2 OR (a.state = 2 AND a.ends_at <= @now))";

    private static readonly OwnItemSql.Source Source = new($"""
        SELECT a.id, a.title, a.area_code, a.starts_at, a.ends_at, a.time_zone,
               CASE WHEN {Over} THEN greatest(a.state, 3::smallint) ELSE a.state END AS state,
               CASE WHEN a.host_id = @user THEN 0::smallint ELSE me.state END AS mine,
               {ActivitySql.Waiting} AS waiting, NULL::uuid AS listing_id, a.starts_at AS ordered_at,
               a.host_id AS person_id, {ActivitySql.Going} AS going, a.capacity::int AS capacity,
               (SELECT h.id FROM wecan.conversations h
                WHERE h.activity_id = a.id AND (a.host_id = @user OR me.state = 2)) AS conversation_id
        FROM wecan.activities a
        LEFT JOIN wecan.activity_members me ON me.activity_id = a.id AND me.user_id = @user
        WHERE a.id IN (SELECT h.id FROM wecan.activities h WHERE h.host_id = @user
                       UNION ALL
                       SELECT m.activity_id FROM wecan.activity_members m
                       WHERE m.user_id = @user AND m.state IN (1, 2, 6))
          AND {Over} = @past AND (a.state < 4 OR a.published_at IS NOT NULL) AND {ActivitySql.Visible}
        """,
        state => ActivityCodes.Code((ActivityState)state),
        mine => mine is 0 ? "host" : ActivityCodes.Code((ActivityMemberState)mine), SoonestFirst: true,
        Invited: (short)ActivityMemberState.Invited, WithPerson: (item, host) => item with { Host = host }, HasSeats: true);

    public OwnItemType Type => OwnItemType.Activity;

    public Task<Outcome<Page<OwnItem>>> ListAsync(Guid userId, bool past, bool needsAnswer, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        OwnItemSql.ListAsync(dataSource, storage, Source, userId, past, needsAnswer, page, now,
            cancellationToken);
}
