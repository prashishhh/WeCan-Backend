using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.Appeals;

/// <summary>Empties the texts of appeals twelve months after the decision, like the copies of reports.</summary>
public sealed class AppealTextCleanup(IAppeals appeals, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "appeal texts";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        appeals.RemoveTextsAsync(clock.GetUtcNow().AddMonths(-ModerationRules.CopyKeptForMonths), cancellationToken);
}
