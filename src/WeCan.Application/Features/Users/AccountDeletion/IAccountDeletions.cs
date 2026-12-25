namespace WeCan.Application.Features.Users.AccountDeletion;

/// <summary>
/// Stores account deletions: the request, the choice to cancel offered after a sign-in, the cancellation and, once the
/// recovery window has closed, the removal of the account's personal data.
/// </summary>
public interface IAccountDeletions
{
    /// <summary>
    /// Schedules the deletion of an active account and signs out every device, in one transaction under the account's
    /// device admission lock, so no sign-in can start a session that outlives the request.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="sessionId">The calling session, which must be live and have signed in at or after
    /// <paramref name="signedInSince"/>.</param>
    /// <param name="signedInSince">The earliest sign-in time that counts as recent.</param>
    /// <param name="now">The request time. The deletion completes 30 days later.</param>
    /// <param name="cancellationToken">Cancels the request before it commits.</param>
    Task<DeletionRequestOutcome> RequestAsync(Guid userId, Guid sessionId, DateTimeOffset signedInSince,
        DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Schedules the deletion of an account whose holder proved who they are on the account page. Suspended, banned and
    /// deactivated accounts are accepted too, and an open restriction stays.
    /// </summary>
    /// <param name="userId">The account.</param>
    /// <param name="credentialStamp">The security stamp read with the password, or null for another proof.</param>
    /// <param name="now">The request time. The deletion completes 30 days later.</param>
    /// <param name="cancellationToken">Cancels the request before it commits.</param>
    Task<DeletionRequestOutcome> RequestProvenAsync(Guid userId, string? credentialStamp, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns when the account's pending deletion completes, or null when the account is not pending deletion or
    /// its window has already closed.
    /// </summary>
    Task<DateTimeOffset?> FindPendingAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Stores a single-use choice to cancel the account's pending deletion, with the security stamp read with the
    /// password. Only the token's hash is kept.
    /// </summary>
    Task CreateCancelChoiceAsync(Guid userId, string token, string? credentialStamp, DateTimeOffset now,
        DateTimeOffset expiresAt, CancellationToken cancellationToken);

    /// <summary>
    /// Uses up a cancel choice and, when it is live, the account is still pending deletion within its window and its
    /// security stamp is unchanged, makes the account active again. Of two concurrent uses, only one succeeds.
    /// </summary>
    Task<DeletionCancelOutcome> CancelAsync(string token, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Cancels the pending deletion of an account whose holder proved who they are on the account page. The account
    /// becomes active, or suspended or banned again.
    /// </summary>
    Task<DeletionCancelOutcome> CancelProvenAsync(Guid userId, string? credentialStamp, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Completes up to <paramref name="limit"/> deletions whose window has closed, one transaction each: removes the
    /// account's profile, contacts, credentials, links and sign-in records, holds its username for 90 days and keeps
    /// only the identifier, status and dates.
    /// </summary>
    /// <returns>The completed accounts, with the address their final notice goes to.</returns>
    Task<IReadOnlyList<CompletedDeletion>> CompleteDueAsync(DateTimeOffset now, int limit,
        CancellationToken cancellationToken);
}

/// <summary>The outcome of a deletion request.</summary>
public abstract record DeletionRequestOutcome
{
    private DeletionRequestOutcome() { }

    /// <summary>The deletion is scheduled and every device signed out.</summary>
    /// <param name="DueAt">When the deletion completes.</param>
    /// <param name="Email">The account's confirmed email address for the notice, or null.</param>
    /// <param name="SignedOut">How many devices were signed out, the calling one included.</param>
    public sealed record Scheduled(DateTimeOffset DueAt, string? Email, int SignedOut) : DeletionRequestOutcome
    {
        /// <summary>Keeps the address out of any log line that formats the outcome.</summary>
        public override string ToString() => nameof(Scheduled);
    }

    /// <summary>The calling session signed in too long ago. Nothing changed.</summary>
    public sealed record SignInTooOld : DeletionRequestOutcome;

    /// <summary>The account is not active or the session is no longer live. Nothing changed.</summary>
    public sealed record Unavailable : DeletionRequestOutcome;
}

/// <summary>The outcome of using a cancel choice.</summary>
public abstract record DeletionCancelOutcome
{
    private DeletionCancelOutcome() { }

    /// <summary>The account is active again.</summary>
    /// <param name="UserId">The account.</param>
    /// <param name="Email">The account's confirmed email address for the notice, or null.</param>
    /// <param name="CredentialStamp">The security stamp the choice was made with, for the device admission.</param>
    public sealed record Cancelled(Guid UserId, string? Email, string? CredentialStamp) : DeletionCancelOutcome
    {
        /// <summary>Keeps the address out of any log line that formats the outcome.</summary>
        public override string ToString() => nameof(Cancelled);
    }

    /// <summary>
    /// The choice was used, expired, made before a password reset, or the deletion has completed. Nothing changed.
    /// </summary>
    public sealed record Expired : DeletionCancelOutcome;
}

/// <summary>A completed deletion.</summary>
/// <param name="UserId">The account, which now holds no personal data.</param>
/// <param name="Email">The address the account had, for the final notice, or null. Not stored anywhere any more.</param>
public sealed record CompletedDeletion(Guid UserId, string? Email)
{
    /// <summary>Keeps the address out of any log line that formats the record.</summary>
    public override string ToString() => nameof(CompletedDeletion);
}
