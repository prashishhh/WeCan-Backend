using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Registration.StartRegistration;

/// <summary>Request body for <c>POST /api/v1/registration/start</c>. Unknown fields are rejected.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StartRegistrationRequest(
    [property: JsonRequired] string Method,
    string? Email = null,
    string? PhoneNumber = null);
