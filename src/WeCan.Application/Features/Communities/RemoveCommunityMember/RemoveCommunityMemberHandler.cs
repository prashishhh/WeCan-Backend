using WeCan.Application.Features.Communities.Members;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.RemoveCommunityMember;

/// <summary>Takes a member out, or an invitation back.</summary>
public sealed class RemoveCommunityMemberHandler(FeatureGate gate, ICommunityMembers members, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="userId">The other person.</param>
    /// <param name="ban">Whether the person may not ask again.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid communityId, Guid userId, bool ban, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        return entry.Refusal
            ?? await members.RemoveAsync(entry.UserId, communityId, userId, ban, clock.GetUtcNow(),
                cancellationToken);
    }
}
