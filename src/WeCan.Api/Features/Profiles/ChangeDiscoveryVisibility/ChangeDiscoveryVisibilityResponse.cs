namespace WeCan.Api.Features.Profiles.ChangeDiscoveryVisibility;

/// <summary>The visibility after the change.</summary>
/// <param name="Visible">Whether others may now see the profile.</param>
public sealed record ChangeDiscoveryVisibilityResponse(bool Visible);
