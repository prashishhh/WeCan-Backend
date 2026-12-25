using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Opportunities.GetOpportunity;

/// <summary>Reads one listing as the caller may see it.</summary>
public sealed class GetOpportunityHandler(FeatureGate gate, IOpportunities opportunities, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="opportunityId">The listing.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<OpportunityDetails>> HandleAsync(Guid opportunityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        return entry.Refusal is { } refusal
            ? new Outcome<OpportunityDetails>.Refused(refusal)
            : await opportunities.GetAsync(entry.UserId, opportunityId, clock.GetUtcNow(), cancellationToken);
    }
}
