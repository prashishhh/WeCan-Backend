namespace WeCan.Api.Features.Login.StartPasswordReset;

/// <summary>
/// Response for an accepted reset request. The same fields come back whether or not an account has the contact.
/// Never includes the code or the full address.
/// </summary>
/// <param name="ResetId">The identifier to send back with the code.</param>
/// <param name="MaskedDestination">The contact as typed, partly hidden.</param>
/// <param name="DeliveryChannel"><c>email</c> or <c>whatsapp</c>, from the kind of contact typed.</param>
/// <param name="NextStep">Always <c>verifyOtp</c>.</param>
/// <param name="OtpExpiresInSeconds">How long a code works.</param>
/// <param name="ResendAvailableInSeconds">How long until another code may be requested.</param>
public sealed record PasswordResetStartedResponse(
    Guid ResetId,
    string MaskedDestination,
    string DeliveryChannel,
    string NextStep,
    int OtpExpiresInSeconds,
    int ResendAvailableInSeconds);
