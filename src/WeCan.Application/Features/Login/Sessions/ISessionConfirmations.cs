namespace WeCan.Application.Features.Login.Sessions;

/// <summary>
/// Stores the confirmations of who is using a session. Only keyed verifiers of the values are kept, and each works
/// once.
/// </summary>
public interface ISessionConfirmations
{
    /// <summary>
    /// Starts a confirmation for a live session of an active account and ends the session's earlier ones. Returns
    /// false when the session or the account no longer qualifies.
    /// </summary>
    Task<bool> StartAsync(NewSessionConfirmation confirmation, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the account of a confirmation that still waits for its person, or null when it is unknown, used,
    /// replaced or expired, its session ended, or the account became inactive or changed its password since.
    /// </summary>
    Task<Guid?> FindOpenAsync(byte[] confirmationVerifier, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Stores the code for the app once the person proved to be <see cref="SessionApproval.UserId"/>. Returns false
    /// when the confirmation is no longer open for that account; of two concurrent approvals, one succeeds.
    /// </summary>
    Task<bool> ApproveAsync(SessionApproval approval, CancellationToken cancellationToken);

    /// <summary>
    /// Ends a live code and, when it belongs to the session and the PKCE verifier matches, notes on the session that
    /// it was confirmed. A code from another session or with a wrong verifier is ended too.
    /// </summary>
    Task<SessionConfirmationOutcome> CompleteAsync(SessionConfirmationAttempt attempt,
        CancellationToken cancellationToken);
}

/// <summary>A confirmation to start.</summary>
/// <param name="UserId">The account of the session.</param>
/// <param name="SessionId">The session to confirm.</param>
/// <param name="ConfirmationVerifier">The keyed verifier stored in place of the value the app receives.</param>
/// <param name="Now">When the app asked.</param>
/// <param name="ExpiresAt">When the confirmation stops waiting for its person.</param>
public sealed record NewSessionConfirmation(Guid UserId, Guid SessionId, byte[] ConfirmationVerifier,
    DateTimeOffset Now, DateTimeOffset ExpiresAt);

/// <summary>A person's proof on the sign-in page.</summary>
/// <param name="ConfirmationVerifier">The keyed verifier of the confirmation.</param>
/// <param name="UserId">The account the person proved to own.</param>
/// <param name="CodeVerifier">The keyed verifier stored in place of the code for the app.</param>
/// <param name="CodeChallenge">The page request's PKCE S256 challenge, which redeeming must match.</param>
/// <param name="Now">When the person proved who they are.</param>
/// <param name="CodeExpiresAt">When the code stops working.</param>
public sealed record SessionApproval(byte[] ConfirmationVerifier, Guid UserId, byte[] CodeVerifier,
    string CodeChallenge, DateTimeOffset Now, DateTimeOffset CodeExpiresAt);

/// <summary>An attempt of the app to redeem a code.</summary>
/// <param name="UserId">The account of the calling session.</param>
/// <param name="SessionId">The calling session.</param>
/// <param name="CodeVerifier">The keyed verifier of the code.</param>
/// <param name="PkceVerifier">The PKCE verifier, checked against the stored S256 challenge.</param>
/// <param name="Now">When the attempt was made.</param>
public sealed record SessionConfirmationAttempt(Guid UserId, Guid SessionId, byte[] CodeVerifier, string PkceVerifier,
    DateTimeOffset Now)
{
    /// <summary>Keeps the PKCE verifier out of any log line that formats the attempt.</summary>
    public override string ToString() => nameof(SessionConfirmationAttempt);
}

/// <summary>The outcome of redeeming a code.</summary>
public enum SessionConfirmationOutcome
{
    /// <summary>The session is confirmed.</summary>
    Confirmed,

    /// <summary>The code is unknown, used, expired or foreign, or its verifier is wrong.</summary>
    Rejected,

    /// <summary>The account is no longer active.</summary>
    Unavailable
}
