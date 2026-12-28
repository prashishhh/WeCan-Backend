using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Opportunities.GetOpportunity;

/// <summary>Reads one listing as the caller may see it.</summary>
public sealed class GetOpportunityHandler(FeatureGate gate, IOpportunities opportunities, ISavedItems saved,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="opportunityId">The listing.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<OpportunityDetails>> HandleAsync(Guid opportunityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<OpportunityDetails>.Refused(refusal);
        }

        var found = await opportunities.GetAsync(entry.UserId, opportunityId, clock.GetUtcNow(), cancellationToken);
        return found is Outcome<OpportunityDetails>.Done(var details)
            ? new Outcome<OpportunityDetails>.Done(details with
            {
                IsSaved = await saved.HasAsync(entry.UserId, SavedItemType.Opportunity, opportunityId, cancellationToken)
            })
            : found;
    }
}
