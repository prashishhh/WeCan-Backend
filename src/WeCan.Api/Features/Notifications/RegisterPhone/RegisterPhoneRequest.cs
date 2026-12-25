using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Notifications.RegisterPhone;

/// <summary>The phone the caller is using.</summary>
/// <param name="RegistrationId">The Firebase installation ID of the app on this phone.</param>
/// <param name="Language">The language of the alerts: <c>en</c> or <c>ne</c>.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RegisterPhoneRequest(string? RegistrationId = null, string? Language = null);
