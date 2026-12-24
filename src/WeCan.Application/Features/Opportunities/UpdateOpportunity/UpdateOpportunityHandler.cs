using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Opportunities;

namespace WeCan.Application.Features.Opportunities.UpdateOpportunity;

/// <summary>Replaces what a listing says. A changed text of a published one goes to staff again.</summary>
public sealed class UpdateOpportunityHandler(FeatureGate gate, OpportunityCheck check, IOpportunities opportunities,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller. Answers the code of the state after the change.</summary>
    /// <param name="opportunityId">The listing.</param>
    /// <param name="command">What the publisher entered. It replaces everything.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<string>> HandleAsync(Guid opportunityId, OpportunityCommand command,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<string>.Refused(refusal);
        }

        var listing = await check.CheckAsync(command, cancellationToken);
        if (listing is Outcome<Listing>.Refused wrong)
        {
            return new Outcome<string>.Refused(wrong.Reason);
        }

        return await opportunities.UpdateAsync(entry.UserId, opportunityId, ((Outcome<Listing>.Done)listing).Value,
            clock.GetUtcNow(), cancellationToken) switch
        {
            Outcome<OpportunityState>.Done done => new Outcome<string>.Done(OpportunityCodes.Code(done.Value)),
            Outcome<OpportunityState>.Refused no => new Outcome<string>.Refused(no.Reason),
            _ => throw new InvalidOperationException("Unexpected change outcome.")
        };
    }
}
