using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.BanRecords;

/// <summary>Removes what is kept after a ban once its time is over, also when the comparison is switched off.</summary>
public sealed class BanRecordCleanup(IBanRecords records, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "ban records";

    /// <inheritdoc />
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return await records.RemoveExpiredAsync(now, cancellationToken)
            + await records.RemoveTextsAsync(now.AddMonths(-ModerationRules.CopyKeptForMonths), cancellationToken);
    }
}
