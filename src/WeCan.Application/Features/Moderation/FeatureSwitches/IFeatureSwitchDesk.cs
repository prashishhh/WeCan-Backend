using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Moderation.FeatureSwitches;

/// <summary>The switches of the Discovery features, as managers see and change them.</summary>
/// <remarks>The requests of people read <c>IFeatureSwitches</c>, whose role can change nothing.</remarks>
public interface IFeatureSwitchDesk
{
    /// <summary>Every feature in its fixed order, with its last change.</summary>
    Task<IReadOnlyList<FeatureSwitch>> ListAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Opens or closes a feature and records who did it and why, in one step. Returns the switch, or null when it is in
    /// that position already or the manager is not active any more.
    /// </summary>
    Task<FeatureSwitch?> SetAsync(DiscoveryFeature feature, bool isOn, StaffDecision decision,
        CancellationToken cancellationToken);
}

/// <summary>One switch.</summary>
/// <param name="Feature">The feature.</param>
/// <param name="IsOn">Whether people can use it.</param>
/// <param name="ChangedAt">When it was last changed.</param>
/// <param name="ChangedBy">
/// The manager who changed it, or null when an operator did it on the server or nobody has yet.
/// </param>
/// <param name="Reason">Why, or null as above.</param>
public sealed record FeatureSwitch(DiscoveryFeature Feature, bool IsOn, DateTimeOffset ChangedAt, string? ChangedBy,
    string? Reason)
{
    /// <summary>The stable code of the feature.</summary>
    public string FeatureCode => DiscoveryFeatureCodes.Code(Feature);
}
