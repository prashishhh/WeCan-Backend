using WeCan.Application.Features.Activities.Members;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Activities.AcceptActivityMember;

/// <summary>Gives a person who asked a seat.</summary>
public sealed class AcceptActivityMemberHandler(FeatureGate gate, IActivityMembers members, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="activityId">The activity.</param>
    /// <param name="userId">The other person.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid activityId, Guid userId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Activities, cancellationToken);
        return entry.Refusal
            ?? await members.DecideAsync(entry.UserId, activityId, userId, HostDecision.Accept,
                clock.GetUtcNow(), cancellationToken);
    }
}
