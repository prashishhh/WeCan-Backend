using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Registration;

namespace WeCan.Application.Features.Registration.RedeemRegistrationHandoff;

/// <summary>
/// Exchanges the one-time code of a Google or Apple sign-up for a registration token, so the app continues the
/// sign-up with the same steps as an email sign-up: personal details, username, consents and completion.
/// </summary>
/// <remarks>
/// The code reached the app in a redirect, where it could be seen. It is accepted only with the PKCE verifier of the
/// authorization request that produced it, works once and lasts two minutes. The token never travels in a redirect.
/// </remarks>
public sealed class RedeemRegistrationHandoffHandler(
    IRegistrationHandoffs handoffs,
    IVerificationHasher hasher,
    TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<RedeemRegistrationHandoffResult> HandleAsync(RedeemRegistrationHandoffCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ExternalSignInRules.IsWellFormedSecret(command.Code)
            || command.CodeVerifier is not { Length: >= 43 and <= 128 })
        {
            return new RedeemRegistrationHandoffResult.Invalid();
        }

        var token = RegistrationToken.Generate();
        var outcome = await handoffs.RedeemAsync(new HandoffAttempt(hasher.HandoffVerifier(command.Code!),
            command.CodeVerifier, Guid.NewGuid(), hasher.TokenVerifier(token), clock.GetUtcNow()), cancellationToken);
        return outcome switch
        {
            HandoffOutcome.Redeemed redeemed => new RedeemRegistrationHandoffResult.Redeemed(token,
                redeemed.TokenExpiresAt, redeemed.DraftExpiresAt),
            HandoffOutcome.Rejected => new RedeemRegistrationHandoffResult.Rejected(),
            _ => throw new InvalidOperationException("Unexpected handoff outcome.")
        };
    }
}
