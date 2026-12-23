using WeCan.Application.Features.Registration.CompleteRegistration;

namespace WeCan.Application.Features.Login.CompletePasswordReset;

/// <summary>Sets a new password with a reset token.</summary>
public interface IPasswordResetCompletions
{
    /// <summary>
    /// In one transaction, under a lock on the token and the account: checks that the token is live and the account
    /// active, checks the password against the account rules, stores its hash, ends every reset token and code of
    /// the account and signs out all of its devices. A rejected password changes nothing. Of two concurrent uses of
    /// one token, only one succeeds. The devices' tokens are revoked at the token server once this commits.
    /// </summary>
    Task<ResetCompletionOutcome> CompleteAsync(byte[] tokenVerifier, string password, DateTimeOffset now,
        CancellationToken cancellationToken);
}

/// <summary>The outcome of setting a password.</summary>
public abstract record ResetCompletionOutcome
{
    private ResetCompletionOutcome() { }

    /// <summary>The password changed.</summary>
    /// <param name="UserId">The account.</param>
    /// <param name="Email">The account's confirmed email address, or null for a phone account.</param>
    /// <param name="EmailLookupKey">The upper-case email key that sign-in limits count by, or null.</param>
    /// <param name="PhoneNumber">The account's confirmed E.164 phone number, or null for an email account.</param>
    public sealed record Completed(Guid UserId, string? Email, string? EmailLookupKey, string? PhoneNumber)
        : ResetCompletionOutcome
    {
        /// <summary>Keeps the contacts out of any log line that formats the outcome.</summary>
        public override string ToString() => nameof(Completed);
    }

    /// <summary>The token is not live or the account not active. Nothing changed.</summary>
    public sealed record InvalidToken : ResetCompletionOutcome;

    /// <summary>The password breaks a rule. Nothing changed.</summary>
    /// <param name="Problem">Which rule.</param>
    public sealed record PasswordRejected(PasswordProblem Problem) : ResetCompletionOutcome;
}
