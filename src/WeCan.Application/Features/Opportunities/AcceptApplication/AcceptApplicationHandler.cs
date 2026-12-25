using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Applications;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Opportunities.AcceptApplication;

/// <summary>Accepts an application, which opens the private chat of the two people.</summary>
public sealed class AcceptApplicationHandler(FeatureGate gate, IOpportunityApplications applications, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="opportunityId">The listing.</param>
    /// <param name="applicationId">The application.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Guid>> HandleAsync(Guid opportunityId, Guid applicationId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        return entry.Refusal is { } refusal
            ? new Outcome<Guid>.Refused(refusal)
            : await applications.AcceptAsync(entry.UserId, opportunityId, applicationId, clock.GetUtcNow(),
                cancellationToken);
    }
}
