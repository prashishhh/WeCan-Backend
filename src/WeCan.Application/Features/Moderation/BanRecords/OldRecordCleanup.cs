using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.BanRecords;

/// <summary>Removes closed reports and ended restrictions two years after they ended.</summary>
public sealed class OldRecordCleanup(IBanRecords records, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "old records";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        records.RemoveOldAsync(clock.GetUtcNow().AddMonths(-BanRecordRules.RecordsKeptForMonths), cancellationToken);
}
