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

    /// <summary>
    /// Stores a single-use selection token for the account, with the security stamp read with the password. Only the
    /// token's hash is kept.
    /// </summary>
    Task CreateSelectionAsync(Guid userId, string token, DateTimeOffset now, DateTimeOffset expiresAt,
        string? credentialStamp, CancellationToken cancellationToken);

    /// <summary>
    /// Uses up a selection token. Returns its account and stamp when the token exists, has not been used and has not
    /// expired; otherwise null. Of two concurrent uses, only one succeeds.
    /// </summary>
    Task<ConsumedSelection?> ConsumeSelectionAsync(string token, DateTimeOffset now,
        CancellationToken cancellationToken);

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

    /// <summary>
    /// Lists the account's live sessions, most recently used first. Returns null when the account is no longer
    /// active.
    /// </summary>
    Task<IReadOnlyList<ActiveSession>?> ListAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Signs out the account's sessions chosen by <paramref name="scope"/>, revokes their tokens and records one
    /// event per session. Only live sessions of that account are touched; of two concurrent sign-outs of the same
    /// session, one succeeds.
    /// </summary>
    /// <returns>The number of sessions signed out, or null when the account is no longer active.</returns>
    Task<int?> SignOutAsync(Guid userId, SignOutScope scope, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>A device to admit.</summary>
/// <param name="UserId">The account that signed in.</param>
/// <param name="ClientId">The app client the tokens are for.</param>
/// <param name="Scopes">The scopes the request was granted.</param>
/// <param name="DeviceLabel">A coarse device kind, such as iPhone, shown when choosing a device to sign out.</param>
/// <param name="Now">The sign-in time.</param>
/// <param name="Replacing">A session the person chose to sign out to make room, or null.</param>
/// <param name="CredentialStamp">
/// The account's security stamp read with the password. When set, the session starts only while the account still
/// has it, so a password reset in between refuses the admission.
/// </param>
public sealed record NewSession(Guid UserId, string ClientId, IReadOnlyList<string> Scopes, string DeviceLabel,
    DateTimeOffset Now, Guid? Replacing = null, string? CredentialStamp = null);

/// <summary>A used-up selection token.</summary>
/// <param name="UserId">The account whose password was accepted.</param>
/// <param name="CredentialStamp">The account's security stamp when the password was accepted.</param>
public sealed record ConsumedSelection(Guid UserId, string? CredentialStamp);

/// <summary>Which sessions of an account a sign-out ends.</summary>
public abstract record SignOutScope
{
    private SignOutScope() { }

    /// <summary>Exactly one session.</summary>
    /// <param name="SessionId">The session to end.</param>
    public sealed record One(Guid SessionId) : SignOutScope;

    /// <summary>Every session except the one making the request.</summary>
    /// <param name="KeptSessionId">The session that stays signed in.</param>
    public sealed record AllExcept(Guid KeptSessionId) : SignOutScope;
}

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

    /// <summary>The password was reset after it was checked. Nothing changed.</summary>
    public sealed record CredentialsChanged : SessionAdmission;
}
