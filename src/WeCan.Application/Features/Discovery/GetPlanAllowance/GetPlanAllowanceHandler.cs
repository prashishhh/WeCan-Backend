using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Discovery.GetPlanAllowance;

/// <summary>Tells the caller what they can still plan, before they fill in a form.</summary>
/// <remarks>It promises nothing. Creating and publishing ask again under a lock.</remarks>
public sealed class GetPlanAllowanceHandler(ICurrentCaller caller, IFeatureSwitches switches, IActivities activities,
    IEvents events, IOpportunities opportunities, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<OwnPlanAllowance>> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return Refused(new Refusal.Forbidden());
        }

        var on = await switches.OnAsync(cancellationToken);
        var now = clock.GetUtcNow();
        PlanAllowance? left = null;
        if (on.Contains(DiscoveryFeature.Activities))
        {
            switch (await activities.ReadAllowanceAsync(account.UserId, now, cancellationToken))
            {
                case Outcome<PlanAllowance>.Done found:
                    left = found.Value;
                    break;
                case Outcome<PlanAllowance>.Refused refused:
                    return Refused(refused.Reason);
            }
        }

        EventAllowance? eventsLeft = null;
        if (on.Contains(DiscoveryFeature.Events))
        {
            switch (await events.ReadAllowanceAsync(account.UserId, now, cancellationToken))
            {
                case Outcome<EventAllowance>.Done found:
                    eventsLeft = found.Value;
                    break;
                case Outcome<EventAllowance>.Refused refused:
                    return Refused(refused.Reason);
            }
        }

        PlanAllowance? opportunitiesLeft = null;
        if (on.Contains(DiscoveryFeature.Opportunities))
        {
            switch (await opportunities.ReadAllowanceAsync(account.UserId, now, cancellationToken))
            {
                case Outcome<PlanAllowance>.Done found:
                    opportunitiesLeft = found.Value;
                    break;
                case Outcome<PlanAllowance>.Refused refused:
                    return Refused(refused.Reason);
            }
        }

        return left is null && eventsLeft is null && opportunitiesLeft is null
            ? Refused(new Refusal.NotFound())
            : new Outcome<OwnPlanAllowance>.Done(new OwnPlanAllowance(left, eventsLeft, opportunitiesLeft));
    }

    private static Outcome<OwnPlanAllowance>.Refused Refused(Refusal reason) => new(reason);
}
