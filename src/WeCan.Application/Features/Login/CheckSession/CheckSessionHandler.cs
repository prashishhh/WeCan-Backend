using WeCan.Application.Features.Login.Sessions;

namespace WeCan.Application.Features.Login.CheckSession;

/// <summary>
/// Decides, on every request made with a WeCan access token, whether the device session behind the token is still
/// live, so signing a device out takes effect on its next request rather than when its token expires.
/// </summary>
/// <remarks>
/// A session is live while it is not signed out or replaced, has been used within 30 days, is under 90 days old and
/// its token server authorization is still valid; reuse of an old refresh token revokes that authorization. Account
/// status is checked by each operation, which answers 403 for an inactive account, as it does for external tokens.
/// </remarks>
public sealed class CheckSessionHandler(IDeviceSessions sessions, TimeProvider clock)
{
    /// <summary>Runs the operation. Returns true when the request may continue.</summary>
    /// <param name="sessionId">The session named in the access token.</param>
    /// <param name="userId">The account named in the same token.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task<bool> HandleAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return sessionId != Guid.Empty && userId != Guid.Empty
            && await sessions.IsLiveAsync(sessionId, userId, clock.GetUtcNow(), cancellationToken);
    }
}
