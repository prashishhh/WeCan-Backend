using WeCan.Application.Features.Communities.Members;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.DeclineCommunityMember;

/// <summary>Declines a request to join.</summary>
public sealed class DeclineCommunityMemberHandler(FeatureGate gate, ICommunityMembers members, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="userId">The other person.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid communityId, Guid userId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        return entry.Refusal
            ?? await members.AnswerAsync(entry.UserId, communityId, userId, accept: false, clock.GetUtcNow(),
                cancellationToken);
    }
}
