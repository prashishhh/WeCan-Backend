namespace WeCan.Application.Features.Registration.VerifyRegistrationOtp;

/// <summary>Input for checking a registration code, as received from the client and not yet validated.</summary>
/// <param name="RegistrationId">The attempt reference returned by start.</param>
/// <param name="Otp">The six-digit code, including leading zeros.</param>
public sealed record VerifyRegistrationOtpCommand(Guid RegistrationId, string? Otp);
