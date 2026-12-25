using WeCan.Application.Features.Communities.Members;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Communities.JoinCommunity;

/// <summary>Joins a community, or asks its admins.</summary>
public sealed class JoinCommunityHandler(FeatureGate gate, ICommunityMembers members, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="communityId">The community.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<string>> HandleAsync(Guid communityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Communities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<string>.Refused(refusal);
        }

        return await members.JoinAsync(entry.UserId, communityId, clock.GetUtcNow(), cancellationToken) switch
        {
            Outcome<CommunityMemberState>.Done done => new Outcome<string>.Done(CommunityCodes.Code(done.Value)),
            Outcome<CommunityMemberState>.Refused no => new Outcome<string>.Refused(no.Reason),
            _ => throw new InvalidOperationException("Unexpected join outcome.")
        };
    }
}
