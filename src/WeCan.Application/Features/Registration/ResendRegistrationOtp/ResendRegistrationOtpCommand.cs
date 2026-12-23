namespace WeCan.Application.Features.Registration.ResendRegistrationOtp;

/// <summary>Input for sending a fresh code for an unverified draft.</summary>
/// <param name="RegistrationId">The attempt reference returned by start.</param>
/// <param name="IdempotencyKey">Optional client key that makes a retried request replay the first result.</param>
public sealed record ResendRegistrationOtpCommand(Guid RegistrationId, string? IdempotencyKey = null);
