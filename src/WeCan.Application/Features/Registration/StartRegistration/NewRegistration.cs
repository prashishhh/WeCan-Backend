using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.StartRegistration;

/// <summary>A new unverified draft and its first registration challenge. Holds only keyed verifiers.</summary>
public sealed record NewRegistration(
    Guid RegistrationId,
    Guid ChallengeId,
    RegistrationMethod Method,
    string Destination,
    byte[] DestinationKey,
    byte[] CodeVerifier,
    DateTimeOffset StartedAt);
