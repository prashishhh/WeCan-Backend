namespace WeCan.Api.Features.Registration.StartRegistration;

public sealed record StartRegistrationResponse(
    Guid RegistrationId,
    string MaskedDestination,
    string DeliveryChannel,
    string NextStep,
    int OtpExpiresInSeconds,
    int ResendAvailableInSeconds);
