namespace WeCan.Application.Features.Discovery.ListDiscoveryFeatures;

/// <summary>The outcome of listing the open features. Contains no HTTP types.</summary>
public abstract record ListDiscoveryFeaturesResult
{
    private ListDiscoveryFeaturesResult() { }

    /// <summary>The codes of the features that are on, in their fixed order.</summary>
    public sealed record Found(IReadOnlyList<string> Features) : ListDiscoveryFeaturesResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ListDiscoveryFeaturesResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ListDiscoveryFeaturesResult;
}
