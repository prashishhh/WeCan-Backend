using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Profiles.ChangeDiscoveryVisibility;

/// <summary>Whether others may see the caller's Discovery profile. The account is always the caller's own.</summary>
/// <param name="Visible">True to appear, false to hide.</param>
/// <param name="ConsentDocumentId">
/// The discovery document the person was shown and accepted. Required to appear, ignored when hiding.
/// </param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChangeDiscoveryVisibilityRequest([property: JsonRequired] bool Visible,
    Guid? ConsentDocumentId = null);
