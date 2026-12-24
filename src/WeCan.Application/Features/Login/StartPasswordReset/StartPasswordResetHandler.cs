using WeCan.Application.Features.Login.PasswordReset;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Login.StartPasswordReset;

/// <summary>
/// Starts a password reset for the email address or phone number a person signs in with, and queues a six-digit
/// code for the account's own contact.
/// </summary>
/// <remarks>
/// <para>
/// The answer never reveals whether an account exists. A contact without an account gets the same response, the
/// same send limits and the same database work; it is just never sent a code. Delivery happens in the background, so
/// the response time does not depend on it either.
/// </para>
/// <para>
/// Sends are counted per contact together with sign-up codes, so alternating between the two flows sends no more
/// messages to one address or number. Network limits are applied by the API before this operation runs.
/// </para>
/// </remarks>
public sealed class StartPasswordResetHandler(
    IPasswordResetRequests requests,
    IVerificationHasher hasher,
    IPhoneNumberParser phoneNumbers,
    PhoneDeliverySettings phoneDelivery,
    PasswordResetOutbox queue,
    TimeProvider clock)
{
    /// <summary>Runs the operation. Cancellation before storage leaves no trace.</summary>
    public async Task<StartPasswordResetResult> HandleAsync(StartPasswordResetCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        // The same rule as the sign-in field: text with an @ is an email address, anything else a phone number.
        CodeDestination? destination = command.Login switch
        {
            null => null,
            var login when login.Contains('@', StringComparison.Ordinal) => RegistrationCodeDelivery.ForEmail(login),
            var login => phoneNumbers.TryParse(login) is { } phone ? new CodeDestination.ToPhone(phone) : null
        };
        if (destination is null)
        {
            return new StartPasswordResetResult.Invalid();
        }

        // A setting of the server, not of the account, so this answer reveals nothing about the number.
        if (destination.Channel == DeliveryChannel.WhatsApp && !phoneDelivery.Enabled)
        {
            return new StartPasswordResetResult.DeliveryUnavailable();
        }

        var resetId = Guid.NewGuid();
        var code = OneTimeCode.Generate();
        var outcome = await requests.CreateAsync(new NewPasswordReset(resetId, destination.Channel,
            destination.LookupKey, hasher.DestinationKey(destination.LookupKey), hasher.CodeVerifier(resetId, code),
            clock.GetUtcNow()), cancellationToken);
        switch (outcome)
        {
            case ResetRequestOutcome.RateLimited limited:
                return new StartPasswordResetResult.RateLimited(limited.RetryAfter);
            case ResetRequestOutcome.ForAccount account:
                // A full queue drops the code. The answer stays the same; the person asks again after the wait.
                queue.TryEnqueue(new PasswordResetCode(destination.Channel, account.Address, code));
                break;
            case ResetRequestOutcome.NoAccount:
                break;
            default:
                throw new InvalidOperationException("Unexpected reset request outcome.");
        }

        return new StartPasswordResetResult.Accepted(resetId, destination.Masked, destination.Channel,
            PasswordResetRules.CodeLifetime, SendQuota.Cooldown);
    }
}
