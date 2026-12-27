using WeCan.Application.Features.Moderation.FeatureSwitches;

namespace WeCan.Api.Features.Moderation.ListFeatureSwitches;

/// <summary>The switches of the Discovery features.</summary>
/// <param name="Items">Every feature, always in the same order.</param>
public sealed record FeatureSwitchListResponse(IReadOnlyList<FeatureSwitchResponse> Items)
{
    internal static FeatureSwitchListResponse From(IReadOnlyList<FeatureSwitch> switches) =>
        new([.. switches.Select(FeatureSwitchResponse.From)]);
}

/// <summary>One switch.</summary>
/// <param name="Feature">people, now, activities, communities, events, places, opportunities or swiping.</param>
/// <param name="IsOn">Whether people can use it.</param>
/// <param name="ChangedAt">When it was last changed, in UTC.</param>
/// <param name="ChangedBy">The manager who changed it. Null when it was changed on the server, or never.</param>
/// <param name="Reason">Why, or null as above.</param>
public sealed record FeatureSwitchResponse(string Feature, bool IsOn, DateTimeOffset ChangedAt, string? ChangedBy,
    string? Reason)
{
    internal static FeatureSwitchResponse From(FeatureSwitch item) =>
        new(item.FeatureCode, item.IsOn, item.ChangedAt, item.ChangedBy, item.Reason);
}
