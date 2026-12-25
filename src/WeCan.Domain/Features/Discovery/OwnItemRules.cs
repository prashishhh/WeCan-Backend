namespace WeCan.Domain.Features.Discovery;

/// <summary>Codes and owners of the lists in My Discovery.</summary>
public static class OwnItemRules
{
    /// <summary>The type with exactly this code, or null for any other text.</summary>
    public static OwnItemType? Parse(string? code) => code switch
    {
        "activity" => OwnItemType.Activity,
        "event" => OwnItemType.Event,
        "community" => OwnItemType.Community,
        "opportunity" => OwnItemType.Opportunity,
        "application" => OwnItemType.Application,
        _ => null
    };

    /// <summary>The feature that owns a list. While it is switched off, the list is not shown.</summary>
    public static DiscoveryFeature Feature(OwnItemType type) => type switch
    {
        OwnItemType.Activity => DiscoveryFeature.Activities,
        OwnItemType.Event => DiscoveryFeature.Events,
        OwnItemType.Community => DiscoveryFeature.Communities,
        OwnItemType.Opportunity or OwnItemType.Application => DiscoveryFeature.Opportunities,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown list.")
    };
}
