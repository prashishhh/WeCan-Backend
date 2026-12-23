using WeCan.Application.Features.Login.Sessions;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.RenewSession;

/// <summary>
/// Decides, each time the app redeems a code or refreshes its tokens, whether the device session may continue, and
/// for how long the next refresh token may live.
/// </summary>
/// <remarks>
/// A session continues only while it is not signed out or replaced, has been used within 30 days, is under 90 days
/// old and its account is active. The refresh token issued never outlives the session, so the 90-day limit holds
/// even without a further check.
/// </remarks>
public sealed class RenewSessionHandler(IDeviceSessions sessions, TimeProvider clock)
{
    /// <summary>
    /// Runs the operation. Returns the lifetime for the next refresh token, or null when the session has ended and
    /// no token may be issued.
    /// </summary>
    /// <param name="sessionId">The session named in the token being redeemed.</param>
    /// <param name="userId">The account named in the same token.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task<TimeSpan?> HandleAsync(Guid sessionId, Guid userId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (sessionId == Guid.Empty || userId == Guid.Empty)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        var expiresAt = await sessions.RenewAsync(sessionId, userId, now, cancellationToken);
        return expiresAt is { } end ? DeviceSessions.RefreshLifetime(now, end) : null;
    }
}
