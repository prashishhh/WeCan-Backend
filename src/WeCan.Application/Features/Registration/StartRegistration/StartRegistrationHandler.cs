using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.StartRegistration;

/// <summary>
/// Starts an email registration: validates the address, stores a draft with a hashed code, then sends the code.
/// </summary>
/// <remarks>
/// The same steps run whether or not the address already belongs to an account, so the response reveals nothing
/// about account existence.
/// </remarks>
public sealed class StartRegistrationHandler(
    IRegistrationDrafts drafts,
    IVerificationHasher hasher,
    IVerificationCodeSender sender,
    TimeProvider clock)
{
    /// <summary>Runs the operation. Cancellation before storage leaves no trace.</summary>
    public async Task<StartRegistrationResult> HandleAsync(StartRegistrationCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        switch (command.Method)
        {
            case "phone" when command.Email is null && !string.IsNullOrWhiteSpace(command.PhoneNumber):
                // WhatsApp delivery is not available yet. The client offers another method.
                return new StartRegistrationResult.DeliveryUnavailable();
            case "email" when command.PhoneNumber is null:
                break;
            default:
                return new StartRegistrationResult.Invalid();
        }

        if (EmailDestination.TryCreate(command.Email) is not { } email)
        {
            return new StartRegistrationResult.Invalid();
        }

        var code = OneTimeCode.Generate();
        var challengeId = Guid.NewGuid();
        var registration = new NewRegistration(Guid.NewGuid(), challengeId, RegistrationMethod.Email, email.Address,
            hasher.DestinationKey(email.LookupKey), hasher.CodeVerifier(challengeId, code), clock.GetUtcNow());

        if (await drafts.TryCreateAsync(registration, cancellationToken) is { } wait)
        {
            return new StartRegistrationResult.RateLimited(wait);
        }

        // Committed before sending: a delivery failure still counts toward the quota.
        if (!await sender.SendRegistrationCodeAsync(email.Address, code, OneTimeCode.Lifetime, cancellationToken))
        {
            return new StartRegistrationResult.DeliveryUnavailable();
        }

        return new StartRegistrationResult.Accepted(registration.RegistrationId, email.Masked, OneTimeCode.Lifetime,
            SendQuota.Cooldown);
    }
}
