using WeCan.Application.Features.Activities.Members;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Activities;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Activities.JoinActivity;

/// <summary>Takes a seat in an activity, or asks its host for one.</summary>
public sealed class JoinActivityHandler(FeatureGate gate, IActivityMembers members, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="activityId">The activity.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<string>> HandleAsync(Guid activityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Activities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<string>.Refused(refusal);
        }

        return await members.JoinAsync(entry.UserId, activityId, clock.GetUtcNow(), cancellationToken) switch
        {
            Outcome<ActivityMemberState>.Done done => new Outcome<string>.Done(ActivityCodes.Code(done.Value)),
            Outcome<ActivityMemberState>.Refused no => new Outcome<string>.Refused(no.Reason),
            _ => throw new InvalidOperationException("Unexpected join outcome.")
        };
    }
}
