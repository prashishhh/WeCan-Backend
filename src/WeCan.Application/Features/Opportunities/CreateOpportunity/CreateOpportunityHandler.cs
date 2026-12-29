using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Opportunities.CreateOpportunity;

/// <summary>Saves a new listing as a draft.</summary>
public sealed class CreateOpportunityHandler(FeatureGate gate, OpportunityCheck check, IOpportunities opportunities,
    TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">What the publisher entered.</param>
    /// <param name="clientId">Given by the app, the same for every attempt to save this draft. Null without one.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<Guid>> HandleAsync(OpportunityCommand command, Guid? clientId,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Opportunities, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Guid>.Refused(refusal);
        }

        if (clientId == Guid.Empty)
        {
            return new Outcome<Guid>.Refused(new Refusal.Invalid("clientOpportunityId"));
        }

        return await check.CheckAsync(command, cancellationToken) switch
        {
            Outcome<Listing>.Done listing =>
                await opportunities.CreateAsync(entry.UserId, listing.Value, clientId, clock.GetUtcNow(),
                    cancellationToken),
            Outcome<Listing>.Refused wrong => new Outcome<Guid>.Refused(wrong.Reason),
            _ => throw new InvalidOperationException("Unexpected check outcome.")
        };
    }
}
