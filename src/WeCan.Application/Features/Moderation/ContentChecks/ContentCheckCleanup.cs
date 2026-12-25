using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.ContentChecks;

/// <summary>Removes the copies of checked content as long after the decision as those of reports.</summary>
public sealed class ContentCheckCleanup(IContentChecks checks, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "content checks";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        checks.RemoveDecidedAsync(clock.GetUtcNow().AddMonths(-ModerationRules.CopyKeptForMonths), cancellationToken);
}
