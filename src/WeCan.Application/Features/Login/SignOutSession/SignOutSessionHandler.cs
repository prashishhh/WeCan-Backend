using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Login.SignOutSession;

/// <summary>Signs out one device of the caller's own account, which may be the calling device itself.</summary>
/// <remarks>
/// A session of another account, an unknown session and one that already ended all give the same not-found outcome,
/// so the operation reveals nothing about other accounts. The device's tokens stop working on its next request.
/// </remarks>
public sealed class SignOutSessionHandler(ICurrentCaller caller, IDeviceSessions sessions, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="sessionId">The session to sign out, from the route.</param>
    /// <param name="cancellationToken">Cancels the sign-out before it is written.</param>
    public async Task<SignOutSessionResult> HandleAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new SignOutSessionResult.Forbidden();
        }

        return await SignOutAsync(sessions, account.UserId, sessionId, clock.GetUtcNow(), cancellationToken);
    }

    /// <summary>Signs out one session of an account and maps the outcome. Shared with signing out this device.</summary>
    internal static async Task<SignOutSessionResult> SignOutAsync(IDeviceSessions sessions, Guid userId,
        Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (sessionId == Guid.Empty)
        {
            return new SignOutSessionResult.NotFound();
        }

        return await sessions.SignOutAsync(userId, new SignOutScope.One(sessionId), now, cancellationToken) switch
        {
            null => new SignOutSessionResult.Forbidden(),
            0 => new SignOutSessionResult.NotFound(),
            _ => new SignOutSessionResult.SignedOut()
        };
    }
}
