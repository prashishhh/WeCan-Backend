namespace WeCan.Api.Features.Discovery.ListDiscoveryFeatures;

/// <summary>The Discovery features that are open.</summary>
/// <param name="Features">
/// Any of people, now, activities, communities, events, places and opportunities. The app shows only these.
/// </param>
public sealed record DiscoveryFeatureListResponse(IReadOnlyList<string> Features);
