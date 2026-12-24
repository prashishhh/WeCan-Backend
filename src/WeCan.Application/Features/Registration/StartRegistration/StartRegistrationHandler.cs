using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.StartRegistration;

/// <summary>
/// Starts an email or phone registration: validates the destination, stores a draft with a hashed code, then sends
/// the code by email or WhatsApp.
/// </summary>
/// <remarks>
/// The same steps run whether or not the destination already belongs to an account, so the response reveals nothing
/// about account existence.
/// </remarks>
public sealed class StartRegistrationHandler(
    IRegistrationDrafts drafts,
    IVerificationHasher hasher,
    RegistrationCodeDelivery delivery,
    IdempotentSends idempotency,
    TimeProvider clock)
{
    /// <summary>The operation name that scopes idempotency keys.</summary>
    public const string Operation = "StartRegistration";

    /// <summary>Runs the operation. Cancellation before storage leaves no trace.</summary>
    public async Task<SendCodeResult> HandleAsync(StartRegistrationCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (command.IdempotencyKey is not null && !IdempotencyKey.IsWellFormed(command.IdempotencyKey))
        {
            return new SendCodeResult.Invalid();
        }

        // Exactly one destination, matching the method.
        var destination = command.Method switch
        {
            "email" when command.PhoneNumber is null => RegistrationCodeDelivery.ForEmail(command.Email),
            "phone" when command.Email is null => delivery.ForPhone(command.PhoneNumber),
            _ => null
        };
        if (destination is null)
        {
            return new SendCodeResult.Invalid();
        }

        // Every spelling of the same destination counts as the same request.
        return await idempotency.RunAsync(Operation, command.IdempotencyKey,
            $"{command.Method}:{destination.LookupKey}", token => SendAsync(destination, token), cancellationToken);
    }

    private async Task<SendCodeResult> SendAsync(CodeDestination destination, CancellationToken cancellationToken)
    {
        var code = OneTimeCode.Generate();
        var challengeId = Guid.NewGuid();
        var registration = new NewRegistration(Guid.NewGuid(), challengeId, destination.Method, destination.Address,
            hasher.DestinationKey(destination.LookupKey), hasher.CodeVerifier(challengeId, code), clock.GetUtcNow());

        if (await drafts.TryCreateAsync(registration, cancellationToken) is { } wait)
        {
            return new SendCodeResult.RateLimited(wait);
        }

        // Committed before sending: a delivery failure still counts toward the quota.
        if (!await delivery.SendAsync(destination, code, cancellationToken))
        {
            return new SendCodeResult.DeliveryUnavailable();
        }

        return new SendCodeResult.Accepted(registration.RegistrationId, destination.Masked, destination.Channel,
            OneTimeCode.Lifetime, SendQuota.Cooldown);
    }
}
