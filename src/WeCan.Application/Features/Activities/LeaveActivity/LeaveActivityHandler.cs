using WeCan.Application.Features.Activities.Members;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Activities.LeaveActivity;

/// <summary>Gives back a seat, takes back a request or refuses an invitation. No reason is asked for.</summary>
public sealed class LeaveActivityHandler(FeatureGate gate, IActivityMembers members, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="activityId">The activity.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid activityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Activities, cancellationToken);
        return entry.Refusal
            ?? await members.LeaveAsync(entry.UserId, activityId, clock.GetUtcNow(), cancellationToken);
    }
}
