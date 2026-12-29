using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Discovery.OwnItems;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Chat;
using WeCan.Domain.Features.Opportunities;
using WeCan.Domain.Features.Discovery;
using WeCan.Infrastructure.Features.Discovery.OwnItems;

namespace WeCan.Infrastructure.Features.Opportunities.Applications;

/// <summary>What a person applied for. The title is the one they saw when they applied, so it tells nothing new.</summary>
internal sealed class PostgresOwnApplications(
    [FromKeyedServices(DependencyInjection.OpportunitiesDatabase)] NpgsqlDataSource dataSource,
    IPhotoStorage storage) : IOwnItems
{
    // After a block, or once the account of the publisher closed, neither the person nor the chat is named.
    private static readonly OwnItemSql.Source Source = new($"""
        SELECT w.id, w.title, NULL::text AS area_code, NULL::timestamptz AS starts_at, NULL::timestamptz AS ends_at,
               NULL::text AS time_zone, w.state, 0::smallint AS mine, NULL::int AS waiting,
               CASE WHEN {OpportunitySql.Visible} THEN l.id END AS listing_id, w.applied_at AS ordered_at,
               CASE WHEN o.reachable THEN l.publisher_id END AS person_id, NULL::int AS going, NULL::int AS capacity,
               CASE WHEN o.reachable THEN c.conversation_id END AS conversation_id
        FROM wecan.opportunity_applications w
        JOIN wecan.opportunities l ON l.id = w.opportunity_id
        CROSS JOIN LATERAL (SELECT wecan.may_interact(@user, l.publisher_id) AS reachable) o
        LEFT JOIN wecan.conversation_links c ON c.kind = {(short)ChatLinkKind.Application} AND c.source_id = w.id
        WHERE w.applicant_id = @user AND (w.state > 1) = @past
        """,
        state => OpportunityCodes.Code((ApplicationState)state),
        _ => "applicant",
        WithPerson: (item, publisher) => item with { Publisher = publisher },
        HasSeats: true);

    public OwnItemType Type => OwnItemType.Application;

    public Task<Outcome<Page<OwnItem>>> ListAsync(Guid userId, bool past, bool needsAnswer, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        OwnItemSql.ListAsync(dataSource, storage, Source, userId, past, needsAnswer, page, now,
            cancellationToken);
}
