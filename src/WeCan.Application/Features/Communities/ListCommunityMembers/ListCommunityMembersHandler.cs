using WeCan.Application.Features.Communities.Members;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.ListCommunityMembers;

/// <summary>Lists the members, and for those who answer requests also who waits, is invited or banned.</summary>
public sealed class ListCommunityMembersHandler(FeatureGate gate, ICommunityMembers members)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="status">Which people: accepted, pending, invited or banned.</param>
    /// <param name="cursor">The cursor of the page before.</param>
    /// <param name="limit">The wanted page size.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<Outcome<Page<CommunityMember>>> HandleAsync(Guid communityId, string? status, string? cursor,
        int? limit, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Page<CommunityMember>>.Refused(refusal);
        }

        return CommunityCodes.ParseListed(status) is { } state && PageRequest.TryCreate(cursor, limit) is { } page
            ? await members.ListAsync(entry.UserId, communityId, state, page, cancellationToken)
            : new Outcome<Page<CommunityMember>>.Refused(new Refusal.Invalid());
    }
}
