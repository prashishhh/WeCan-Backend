namespace WeCan.Api.Features.Registration;

/// <summary>
/// Response for an accepted start or resend. Never includes the code or the full address.
/// </summary>
public sealed record CodeSentResponse(
    Guid RegistrationId,
    string MaskedDestination,
    string DeliveryChannel,
    string NextStep,
    int OtpExpiresInSeconds,
    int ResendAvailableInSeconds);
