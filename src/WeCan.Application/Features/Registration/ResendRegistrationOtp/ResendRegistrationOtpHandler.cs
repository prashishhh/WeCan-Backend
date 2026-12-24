using System.Globalization;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.ResendRegistrationOtp;

/// <summary>
/// Sends a fresh code to the destination already stored in an unverified draft, over the same channel. Earlier codes
/// stop working.
/// </summary>
/// <remarks>
/// The destination always comes from the draft, never from the request. Resends share the send quota with starts,
/// and the draft's 24-hour clock is never extended.
/// </remarks>
public sealed class ResendRegistrationOtpHandler(
    IRegistrationResends resends,
    IVerificationHasher hasher,
    RegistrationCodeDelivery delivery,
    IdempotentSends idempotency,
    TimeProvider clock)
{
    /// <summary>The operation name that scopes idempotency keys.</summary>
    public const string Operation = "ResendRegistrationOtp";

    /// <summary>Runs the operation.</summary>
    public async Task<SendCodeResult> HandleAsync(ResendRegistrationOtpCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (command.RegistrationId == Guid.Empty
            || (command.IdempotencyKey is not null && !IdempotencyKey.IsWellFormed(command.IdempotencyKey)))
        {
            return new SendCodeResult.Invalid();
        }

        return await idempotency.RunAsync(Operation, command.IdempotencyKey,
            command.RegistrationId.ToString("N", CultureInfo.InvariantCulture),
            token => SendAsync(command.RegistrationId, token), cancellationToken);
    }

    private async Task<SendCodeResult> SendAsync(Guid registrationId, CancellationToken cancellationToken)
    {
        var code = OneTimeCode.Generate();
        var challengeId = Guid.NewGuid();
        var outcome = await resends.TryReplaceChallengeAsync(new ReplacementChallenge(registrationId, challengeId,
            hasher.CodeVerifier(challengeId, code), clock.GetUtcNow()), cancellationToken);
        switch (outcome)
        {
            case ResendOutcome.NotFound:
                return new SendCodeResult.RegistrationExpired();
            case ResendOutcome.RateLimited limited:
                return new SendCodeResult.RateLimited(limited.RetryAfter);
        }

        var replaced = (ResendOutcome.Replaced)outcome;
        var destination = delivery.FromDraft(replaced.Method, replaced.Destination);

        // Committed before sending: a delivery failure still counts toward the quota.
        if (!await delivery.SendAsync(destination, code, cancellationToken))
        {
            return new SendCodeResult.DeliveryUnavailable();
        }

        return new SendCodeResult.Accepted(registrationId, destination.Masked, destination.Channel,
            OneTimeCode.Lifetime, SendQuota.Cooldown);
    }
}
