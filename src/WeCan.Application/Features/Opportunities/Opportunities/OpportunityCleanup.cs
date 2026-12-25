using WeCan.Application.Features.Discovery.CleanUpDiscovery;

namespace WeCan.Application.Features.Opportunities.Opportunities;

/// <summary>Removes the drafts and unsuccessful applications of listings that closed some time ago. Listings that were public stay.</summary>
public sealed class OpportunityCleanup(IOpportunities opportunities, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "opportunities";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        opportunities.CleanUpAsync(clock.GetUtcNow(), cancellationToken);
}
