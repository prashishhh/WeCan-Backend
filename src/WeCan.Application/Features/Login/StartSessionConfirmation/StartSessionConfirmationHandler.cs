using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.StartSessionConfirmation;

/// <summary>
/// Starts confirming who is using the calling session, for a change that needs a recent sign-in. The app opens the
/// sign-in page with the returned value.
/// </summary>
/// <remarks>
/// The value proves nothing by itself: the page still asks for the password, Google or Apple, and its answer is
/// useful only to this session. A newer confirmation replaces the session's earlier ones.
/// </remarks>
public sealed class StartSessionConfirmationHandler(ICurrentCaller caller, ISessionConfirmations confirmations,
    IVerificationHasher hasher, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the start before it is written.</param>
    public async Task<StartSessionConfirmationResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new StartSessionConfirmationResult.Forbidden();
        }

        var now = clock.GetUtcNow();
        var expiresAt = now + SessionConfirmationRules.ConfirmationLifetime;
        var confirmation = ExternalSignInRules.GenerateSecret();
        return await confirmations.StartAsync(new NewSessionConfirmation(account.UserId, account.SessionId,
            hasher.SessionConfirmationVerifier(confirmation), now, expiresAt), cancellationToken)
            ? new StartSessionConfirmationResult.Started(confirmation, expiresAt)
            : new StartSessionConfirmationResult.Forbidden();
    }
}
