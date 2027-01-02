using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.CompleteSessionConfirmation;

/// <summary>
/// Redeems the code of the sign-in page and notes on the calling session that its person was confirmed, so the
/// changes that need a recent sign-in are possible for the next ten minutes.
/// </summary>
/// <remarks>
/// The code is accepted only from the session that started the confirmation and with the PKCE verifier of the page's
/// request, works once and lasts two minutes. Tokens, the sign-in time and the end of the session stay as they are.
/// </remarks>
public sealed class CompleteSessionConfirmationHandler(ICurrentCaller caller, ISessionConfirmations confirmations,
    IVerificationHasher hasher, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<CompleteSessionConfirmationResult> HandleAsync(CompleteSessionConfirmationCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new CompleteSessionConfirmationResult.Forbidden();
        }

        if (!ExternalSignInRules.IsWellFormedSecret(command.Code)
            || command.CodeVerifier is not { Length: >= 43 and <= 128 })
        {
            return new CompleteSessionConfirmationResult.Rejected();
        }

        var now = clock.GetUtcNow();
        return await confirmations.CompleteAsync(new SessionConfirmationAttempt(account.UserId, account.SessionId,
                hasher.ConfirmationCodeVerifier(command.Code!), command.CodeVerifier, now), cancellationToken) switch
        {
            SessionConfirmationOutcome.Confirmed =>
                new CompleteSessionConfirmationResult.Confirmed(now + SessionConfirmationRules.RecentConfirmation),
            SessionConfirmationOutcome.Rejected => new CompleteSessionConfirmationResult.Rejected(),
            SessionConfirmationOutcome.Unavailable => new CompleteSessionConfirmationResult.Forbidden(),
            _ => throw new InvalidOperationException("Unexpected confirmation outcome.")
        };
    }
}
