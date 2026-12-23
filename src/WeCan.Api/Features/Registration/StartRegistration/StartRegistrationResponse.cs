namespace WeCan.Api.Features.Registration.StartRegistration;

/// <summary>Response for an accepted registration start. Never includes the code or the full address.</summary>
public sealed record StartRegistrationResponse(
    Guid RegistrationId,
    string MaskedDestination,
    string DeliveryChannel,
    string NextStep,
    int OtpExpiresInSeconds,
    int ResendAvailableInSeconds);
