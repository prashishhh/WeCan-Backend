using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Registration.ResendRegistrationOtp;

/// <summary>
/// Request body for <c>POST /api/v1/registration/resend-otp</c>. Unknown fields are rejected, so a destination can
/// never be changed through resend.
/// </summary>
/// <param name="RegistrationId">The attempt reference returned by start.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ResendRegistrationOtpRequest([property: JsonRequired] Guid RegistrationId);
