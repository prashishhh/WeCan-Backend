namespace WeCan.Domain.Features.Discovery;

/// <summary>The stable codes that name each <see cref="DiscoveryFeature"/> outside the database.</summary>
public static class DiscoveryFeatureCodes
{
    /// <summary>The code of a feature.</summary>
    public static string Code(DiscoveryFeature feature) => feature switch
    {
        DiscoveryFeature.People => "people",
        DiscoveryFeature.Now => "now",
        DiscoveryFeature.Activities => "activities",
        DiscoveryFeature.Communities => "communities",
        DiscoveryFeature.Events => "events",
        DiscoveryFeature.Places => "places",
        DiscoveryFeature.Opportunities => "opportunities",
        DiscoveryFeature.Swiping => "swiping",
        _ => throw new ArgumentOutOfRangeException(nameof(feature), feature, "Unknown feature.")
    };

    /// <summary>The feature behind a code, or null when there is none. Codes are lowercase.</summary>
    public static DiscoveryFeature? Parse(string? code)
    {
        foreach (var feature in Enum.GetValues<DiscoveryFeature>())
        {
            if (string.Equals(Code(feature), code, StringComparison.Ordinal))
            {
                return feature;
            }
        }

        return null;
    }
}
