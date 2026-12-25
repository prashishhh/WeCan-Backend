using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Applications;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Opportunities.DeclineApplication;

/// <summary>Declines an application. No chat opens.</summary>
public sealed class DeclineApplicationHandler(FeatureGate gate, IOpportunityApplications applications, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="opportunityId">The listing.</param>
    /// <param name="applicationId">The application.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid opportunityId, Guid applicationId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        return entry.Refusal ?? await applications.DeclineAsync(entry.UserId, opportunityId, applicationId,
            clock.GetUtcNow(), cancellationToken);
    }
}
