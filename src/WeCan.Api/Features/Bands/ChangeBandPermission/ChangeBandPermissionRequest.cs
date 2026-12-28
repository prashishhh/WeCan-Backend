using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Bands.ChangeBandPermission;

/// <summary>A decision about one permission.</summary>
/// <param name="Given">True to give it, false to withdraw it.</param>
/// <param name="DocumentId">The document that the person accepted. Not needed to withdraw.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChangeBandPermissionRequest(bool? Given = null, Guid? DocumentId = null);
