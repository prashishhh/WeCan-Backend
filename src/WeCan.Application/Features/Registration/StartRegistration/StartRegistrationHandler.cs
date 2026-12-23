using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.StartRegistration;

public sealed class StartRegistrationHandler(
    IRegistrationDrafts drafts,
    IVerificationHasher hasher,
    IVerificationCodeSender sender,
    TimeProvider clock)
{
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

        // The same steps run for new, registered and in-progress addresses so responses reveal nothing.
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
