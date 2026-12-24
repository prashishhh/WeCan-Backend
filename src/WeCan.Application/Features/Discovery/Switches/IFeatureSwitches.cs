using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Discovery.Switches;

/// <summary>
/// Which Discovery features are open. A feature is off until an operator turns it on. While it is off its routes answer
/// 404, and no other feature shows its content.
/// </summary>
public interface IFeatureSwitches
{
    /// <summary>The features that are on. A failure to read them opens nothing.</summary>
    Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken);
}
