using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Features.Plans;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Opportunities.UpdateOpportunity;

/// <summary>Replaces what a listing says. A changed text of a published one waits for staff.</summary>
public sealed class UpdateOpportunityHandler(FeatureGate gate, OpportunityCheck check, IOpportunities opportunities,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller. Answers what became of the change.</summary>
    /// <param name="opportunityId">The listing.</param>
    /// <param name="command">What the publisher entered. It replaces everything.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<ChangedContent>> HandleAsync(Guid opportunityId, OpportunityCommand command,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<ChangedContent>.Refused(refusal);
        }

        var listing = await check.CheckAsync(command, cancellationToken);
        if (listing is Outcome<Listing>.Refused wrong)
        {
            return new Outcome<ChangedContent>.Refused(wrong.Reason);
        }

        return await opportunities.UpdateAsync(entry.UserId, opportunityId, ((Outcome<Listing>.Done)listing).Value,
            clock.GetUtcNow(), cancellationToken);
    }
}
