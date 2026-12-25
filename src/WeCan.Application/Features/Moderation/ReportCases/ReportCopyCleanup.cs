using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.ReportCases;

/// <summary>Empties the notes and copied texts of reports twelve months after the decision.</summary>
public sealed class ReportCopyCleanup(IReportCases cases, TimeProvider clock) : IDiscoveryCleanup
{
    /// <inheritdoc />
    public string Name => "report copies";

    /// <inheritdoc />
    public Task<int> RunAsync(CancellationToken cancellationToken) =>
        cases.RemoveCopiesAsync(clock.GetUtcNow().AddMonths(-ModerationRules.CopyKeptForMonths), cancellationToken);
}
