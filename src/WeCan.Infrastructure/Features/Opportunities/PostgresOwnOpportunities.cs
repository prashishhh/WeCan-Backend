using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Discovery.OwnItems;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Opportunities;
using WeCan.Domain.Features.Discovery;
using WeCan.Infrastructure.Features.Discovery.OwnItems;

namespace WeCan.Infrastructure.Features.Opportunities;

/// <summary>The listings a person published, with how many applications wait. A closed draft is not listed.</summary>
internal sealed class PostgresOwnOpportunities(
    [FromKeyedServices(DependencyInjection.OpportunitiesDatabase)] NpgsqlDataSource dataSource,
    IPhotoStorage storage) : IOwnItems
{
    // The time counts, also when the job that ends a listing is late.
    private const string Over = "(l.state = 3 AND l.closes_at <= @now)";

    private static readonly OwnItemSql.Source Source = new($"""
        SELECT l.id, l.title, l.area_code, NULL::timestamptz AS starts_at, l.closes_at AS ends_at,
               NULL::text AS time_zone, CASE WHEN {Over} THEN greatest(l.state, 5::smallint) ELSE l.state END AS state,
               0::smallint AS mine,
               (SELECT count(*)::int FROM wecan.opportunity_applications w
                WHERE w.opportunity_id = l.id AND w.state = 1 AND wecan.may_interact(@user, w.applicant_id)) AS waiting,
               NULL::uuid AS listing_id, l.created_at AS ordered_at
        FROM wecan.opportunities l
        WHERE l.publisher_id = @user AND (l.state > 3 OR {Over}) = @past
          AND (l.state <> 4 OR l.published_at IS NOT NULL) AND l.removed_at IS NULL
        """,
        state => OpportunityCodes.Code((OpportunityState)state),
        _ => "publisher");

    public OwnItemType Type => OwnItemType.Opportunity;

    public Task<Outcome<Page<OwnItem>>> ListAsync(Guid userId, bool past, bool needsAnswer, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        OwnItemSql.ListAsync(dataSource, storage, Source, userId, past, needsAnswer, page, now,
            cancellationToken);
}
