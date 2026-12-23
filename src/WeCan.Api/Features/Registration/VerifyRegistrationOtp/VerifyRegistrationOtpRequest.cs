using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Registration.VerifyRegistrationOtp;

/// <summary>Request body for <c>POST /api/v1/registration/verify-otp</c>. Unknown fields are rejected.</summary>
/// <param name="RegistrationId">The attempt reference returned by start.</param>
/// <param name="Otp">The six-digit code as a string, keeping leading zeros.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VerifyRegistrationOtpRequest(
    [property: JsonRequired] Guid RegistrationId,
    [property: JsonRequired] string Otp);
