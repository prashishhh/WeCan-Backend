namespace WeCan.Application.Features.Login.Sessions;

/// <summary>
/// Stores signed-in devices and links each one to the token server's authorization that holds its tokens.
/// </summary>
public interface IDeviceSessions
{
    /// <summary>
    /// Starts a session for a device, under a lock per account, so concurrent sign-ins can never exceed the
    /// five-device limit. When <see cref="NewSession.Replacing"/> names a live session of the same account, that
    /// session is signed out in the same step.
    /// </summary>
    Task<SessionAdmission> AdmitAsync(NewSession session, CancellationToken cancellationToken);

    /// <summary>Stores a single-use selection token for the account. Only its hash is kept.</summary>
    Task CreateSelectionAsync(Guid userId, string token, DateTimeOffset now, DateTimeOffset expiresAt,
        CancellationToken cancellationToken);

    /// <summary>
    /// Uses up a selection token. Returns its account when the token exists, has not been used and has not expired;
    /// otherwise null. Of two concurrent uses, only one succeeds.
    /// </summary>
    Task<Guid?> ConsumeSelectionAsync(string token, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Records that a live session refreshed its tokens and returns when the session ends at the latest. Returns null
    /// when the session was signed out, replaced, unused for too long or too old, or the account is no longer active.
    /// </summary>
    Task<DateTimeOffset?> RenewAsync(Guid sessionId, Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Checks, without changing anything, that a session of the account is live: not signed out or replaced, used
    /// within 30 days, under 90 days old, and with a valid token server authorization.
    /// </summary>
    Task<bool> IsLiveAsync(Guid sessionId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>A device to admit.</summary>
/// <param name="UserId">The account that signed in.</param>
/// <param name="ClientId">The app client the tokens are for.</param>
/// <param name="Scopes">The scopes the request was granted.</param>
/// <param name="DeviceLabel">A coarse device kind, such as iPhone, shown when choosing a device to sign out.</param>
/// <param name="Now">The sign-in time.</param>
/// <param name="Replacing">A session the person chose to sign out to make room, or null.</param>
public sealed record NewSession(Guid UserId, string ClientId, IReadOnlyList<string> Scopes, string DeviceLabel,
    DateTimeOffset Now, Guid? Replacing = null);

/// <summary>A live session, as shown when choosing a device to sign out. Holds no token or network data.</summary>
public sealed record ActiveSession(Guid Id, string DeviceLabel, DateTimeOffset SignedInAt, DateTimeOffset LastUsedAt);

/// <summary>The result of admitting a device.</summary>
public abstract record SessionAdmission
{
    private SessionAdmission() { }

    /// <summary>The session started.</summary>
    /// <param name="SessionId">The new session, carried in its tokens as <c>sid</c>.</param>
    /// <param name="AuthorizationId">The token server authorization created for it.</param>
    /// <param name="ExpiresAt">When the session ends at the latest.</param>
    public sealed record Admitted(Guid SessionId, string AuthorizationId, DateTimeOffset ExpiresAt)
        : SessionAdmission;

    /// <summary>Five devices are signed in. Nothing changed.</summary>
    /// <param name="Sessions">The live sessions, oldest use first.</param>
    public sealed record LimitReached(IReadOnlyList<ActiveSession> Sessions) : SessionAdmission;

    /// <summary>The account is no longer active. Nothing changed.</summary>
    public sealed record AccountUnavailable : SessionAdmission;
}
