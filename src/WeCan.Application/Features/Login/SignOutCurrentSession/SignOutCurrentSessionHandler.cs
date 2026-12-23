using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignOutSession;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Login.SignOutCurrentSession;

/// <summary>Signs out the calling device: the app's log-out action.</summary>
/// <remarks>
/// The session comes from the validated access token, never from the request. Once it returns, the device's access
/// and refresh tokens no longer work, and the app discards them.
/// </remarks>
public sealed class SignOutCurrentSessionHandler(ICurrentCaller caller, IDeviceSessions sessions, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the sign-out before it is written.</param>
    public async Task<SignOutSessionResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return caller.GetIdentity() is CallerIdentity.Account account
            ? await SignOutSessionHandler.SignOutAsync(sessions, account.UserId, account.SessionId,
                clock.GetUtcNow(), cancellationToken)
            : new SignOutSessionResult.Forbidden();
    }
}
