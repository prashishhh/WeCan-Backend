using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Registration.StartRegistration;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StartRegistrationRequest(
    [property: JsonRequired] string Method,
    string? Email = null,
    string? PhoneNumber = null);
