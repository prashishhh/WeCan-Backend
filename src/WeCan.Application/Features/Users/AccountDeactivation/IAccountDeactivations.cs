namespace WeCan.Application.Features.Users.AccountDeactivation;

/// <summary>Deactivations of accounts and the choice to reactivate them.</summary>
public interface IAccountDeactivations
{
    /// <summary>
    /// Deactivates the account from the session that asks, when it is active and that session signed in at or after
    /// <paramref name="signedInSince"/>. Signs out every device of the account, this one included, and ends open
    /// password reset passes, in the same transaction.
    /// </summary>
    /// <param name="userId">The account, from the caller's access token.</param>
    /// <param name="sessionId">The device session, from the caller's access token.</param>
    /// <param name="signedInSince">The earliest sign-in time that still counts as recent.</param>
    /// <param name="now">The time of the request.</param>
    /// <param name="cancellationToken">Cancels the work before it commits.</param>
    Task<DeactivationOutcome> DeactivateAsync(Guid userId, Guid sessionId, DateTimeOffset signedInSince,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Whether the account is deactivated.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<bool> IsDeactivatedAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Stores a single-use choice to reactivate the account, bound to the credential stamp the sign-in accepted.
    /// Only a hash of <paramref name="token"/> is stored.
    /// </summary>
    /// <param name="userId">The account that signed in.</param>
    /// <param name="token">The random choice token shown on the page.</param>
    /// <param name="credentialStamp">The security stamp when the password was accepted, or null for a provider.</param>
    /// <param name="now">When the choice was made.</param>
    /// <param name="expiresAt">When the choice stops working.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task CreateReactivationChoiceAsync(Guid userId, string token, string? credentialStamp, DateTimeOffset now,
        DateTimeOffset expiresAt, CancellationToken cancellationToken);

    /// <summary>
    /// Uses up the choice and, when it is live, the account still deactivated and its stamp unchanged, makes the
    /// account active again.
    /// </summary>
    /// <param name="token">The choice token the page posted.</param>
    /// <param name="now">The time of the choice.</param>
    /// <param name="cancellationToken">Cancels the work before it commits.</param>
    Task<ReactivationOutcome> ReactivateAsync(string token, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>The result of a deactivation request.</summary>
public abstract record DeactivationOutcome
{
    private DeactivationOutcome()
    {
    }

    /// <summary>The account is deactivated and every device signed out.</summary>
    /// <param name="Email">The account's confirmed address for the notice, or null.</param>
    /// <param name="SignedOut">How many device sessions ended.</param>
    public sealed record Deactivated(string? Email, int SignedOut) : DeactivationOutcome
    {
        /// <summary>Keeps the address out of any log line that formats the outcome.</summary>
        public override string ToString() => $"{nameof(Deactivated)} {{ SignedOut = {SignedOut} }}";
    }

    /// <summary>The session signed in too long ago. Nothing changed.</summary>
    public sealed record SignInTooOld : DeactivationOutcome;

    /// <summary>The account is not active or the session has ended. Nothing changed.</summary>
    public sealed record Unavailable : DeactivationOutcome;
}

/// <summary>The result of the choice to reactivate.</summary>
public abstract record ReactivationOutcome
{
    private ReactivationOutcome()
    {
    }

    /// <summary>The account is active again.</summary>
    /// <param name="UserId">The account.</param>
    /// <param name="Email">The account's confirmed address for the notice, or null.</param>
    /// <param name="CredentialStamp">The stamp the choice was bound to, for the session that starts now.</param>
    public sealed record Reactivated(Guid UserId, string? Email, string? CredentialStamp) : ReactivationOutcome
    {
        /// <summary>Keeps the address and stamp out of any log line that formats the outcome.</summary>
        public override string ToString() => nameof(Reactivated);
    }

    /// <summary>The choice is used, expired or unknown, or the account changed since. Nothing changed.</summary>
    public sealed record Expired : ReactivationOutcome;
}
