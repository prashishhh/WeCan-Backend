using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Login.SignOutOtherSessions;

/// <summary>Signs out every device of the caller's account except the calling one.</summary>
/// <remarks>Repeating the request is harmless: it signs out nothing more and still succeeds.</remarks>
public sealed class SignOutOtherSessionsHandler(ICurrentCaller caller, IDeviceSessions sessions, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the sign-out before it is written.</param>
    public async Task<SignOutOtherSessionsResult> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new SignOutOtherSessionsResult.Forbidden();
        }

        var count = await sessions.SignOutAsync(account.UserId, new SignOutScope.AllExcept(account.SessionId),
            clock.GetUtcNow(), cancellationToken);
        return count is { } signedOut
            ? new SignOutOtherSessionsResult.SignedOut(signedOut)
            : new SignOutOtherSessionsResult.Forbidden();
    }
}
