using WeCan.Application.Features.Discovery.Switches;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Api.IntegrationTests;

/// <summary>Feature switches that a test turns on and off for its own host.</summary>
internal sealed class Switchboard(params DiscoveryFeature[] on) : IFeatureSwitches
{
    public HashSet<DiscoveryFeature> On { get; } = [.. on];

    public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<DiscoveryFeature>>(On);
}
