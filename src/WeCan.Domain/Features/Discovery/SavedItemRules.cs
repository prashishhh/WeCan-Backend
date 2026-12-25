namespace WeCan.Domain.Features.Discovery;

/// <summary>Codes, limits and owners of saved items.</summary>
public static class SavedItemRules
{
    /// <summary>The most items one person keeps.</summary>
    public const int MaxPerPerson = 500;

    /// <summary>The code of a type.</summary>
    public static string Code(SavedItemType type) => type switch
    {
        SavedItemType.Activity => "activity",
        SavedItemType.Community => "community",
        SavedItemType.Event => "event",
        SavedItemType.Place => "place",
        SavedItemType.Opportunity => "opportunity",
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown saved item type.")
    };

    /// <summary>The type with exactly this code, or null for any other text.</summary>
    public static SavedItemType? Parse(string? code)
    {
        foreach (var type in Enum.GetValues<SavedItemType>())
        {
            if (string.Equals(Code(type), code, StringComparison.Ordinal))
            {
                return type;
            }
        }

        return null;
    }

    /// <summary>The feature that owns items of this type. While it is switched off, they are not shown.</summary>
    public static DiscoveryFeature Feature(SavedItemType type) => type switch
    {
        SavedItemType.Activity => DiscoveryFeature.Activities,
        SavedItemType.Community => DiscoveryFeature.Communities,
        SavedItemType.Event => DiscoveryFeature.Events,
        SavedItemType.Place => DiscoveryFeature.Places,
        SavedItemType.Opportunity => DiscoveryFeature.Opportunities,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown saved item type.")
    };
}
