using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Discovery.OwnItems;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Discovery;
using WeCan.Infrastructure.Features.Discovery.OwnItems;

namespace WeCan.Infrastructure.Features.Communities.Communities;

/// <summary>The communities a person belongs to, asked to join or is invited to. A closed draft is not listed.</summary>
internal sealed class PostgresOwnCommunities(
    [FromKeyedServices(DependencyInjection.CommunitiesDatabase)] NpgsqlDataSource dataSource,
    IPhotoStorage storage) : IOwnItems
{
    // Lies above every state, so that the role of a member and the state of anybody else fit in one column.
    private const short Roles = 100;

    private static readonly OwnItemSql.Source Source = new($"""
        SELECT c.id, c.name AS title, c.area_code, NULL::timestamptz AS starts_at, NULL::timestamptz AS ends_at,
               NULL::text AS time_zone, c.state,
               CASE WHEN me.state = 2 THEN ({Roles} + me.role)::smallint ELSE me.state END AS mine,
               CASE WHEN me.role >= 3 AND c.state = 3
                    THEN (SELECT count(*)::int FROM wecan.community_members w
                          WHERE w.community_id = c.id AND w.state = 1) END AS waiting,
               NULL::uuid AS listing_id, me.created_at AS ordered_at
        FROM wecan.community_members me
        JOIN wecan.communities c ON c.id = me.community_id
        WHERE me.user_id = @user AND me.state IN (1, 2, 7)
          AND (c.state = 5) = @past AND (c.state < 5 OR c.opened_at IS NOT NULL) AND {CommunitySql.Visible}
        """,
        state => CommunityCodes.Code((CommunityState)state),
        mine => mine > Roles
            ? CommunityCodes.Code((CommunityRole)(mine - Roles))
            : CommunityCodes.Code((CommunityMemberState)mine),
        Invited: (short)CommunityMemberState.Invited,
        HasCover: true,
        Group: new OwnItemSql.GroupCounts(CommunitySql.MembersOf("f.id"), $"""
            (SELECT {CommunitySql.NewPostsOf("f.id")} FROM wecan.community_members me
             WHERE me.community_id = f.id AND me.user_id = @user)
            """));

    public OwnItemType Type => OwnItemType.Community;

    public Task<Outcome<Page<OwnItem>>> ListAsync(Guid userId, bool past, bool needsAnswer, PageRequest page,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        OwnItemSql.ListAsync(dataSource, storage, Source, userId, past, needsAnswer, page, now,
            cancellationToken);
}
