using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Opportunities.CloseOpportunity;

/// <summary>Closes a listing, for example when somebody was found.</summary>
public sealed class CloseOpportunityHandler(FeatureGate gate, IOpportunities opportunities, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="opportunityId">The listing.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid opportunityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        return entry.Refusal
            ?? await opportunities.CloseAsync(entry.UserId, opportunityId, clock.GetUtcNow(), cancellationToken);
    }
}
