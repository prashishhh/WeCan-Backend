using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Opportunities;

namespace WeCan.Application.Features.Opportunities.PublishOpportunity;

/// <summary>Sends a draft to staff, who check every listing before others see it.</summary>
public sealed class PublishOpportunityHandler(FeatureGate gate, IOpportunities opportunities, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller. Answers the code of the state after it.</summary>
    /// <param name="opportunityId">The listing.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<string>> HandleAsync(Guid opportunityId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<string>.Refused(refusal);
        }

        return await opportunities.PublishAsync(entry.UserId, opportunityId, clock.GetUtcNow(), cancellationToken) switch
        {
            Outcome<OpportunityState>.Done done => new Outcome<string>.Done(OpportunityCodes.Code(done.Value)),
            Outcome<OpportunityState>.Refused no => new Outcome<string>.Refused(no.Reason),
            _ => throw new InvalidOperationException("Unexpected publish outcome.")
        };
    }
}
