using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Registration.CompleteRegistration;

/// <summary>Turns a finished draft into an account exactly once.</summary>
public interface IRegistrationCompletions
{
    /// <summary>
    /// In one transaction: locks the draft and its credential, rechecks every step, creates the account, profile and
    /// consent history, links a Google or Apple identity, then removes the draft and with it the credential. Any
    /// failure leaves no account behind.
    /// </summary>
    /// <param name="access">The caller's draft and credential.</param>
    /// <param name="password">
    /// The password for an email or phone sign-up, where null or empty is refused as too short. Must be null for a
    /// Google or Apple sign-up.
    /// </param>
    /// <param name="cancellationToken">Cancels the operation before the account is committed.</param>
    Task<CompletionOutcome> CompleteAsync(RegistrationAccess access, string? password,
        CancellationToken cancellationToken);
}

/// <summary>The result of a completion attempt.</summary>
public abstract record CompletionOutcome
{
    private CompletionOutcome() { }

    /// <summary>The credential is no longer valid, for example because completion already succeeded.</summary>
    public sealed record VerificationRequired : CompletionOutcome;

    /// <summary>Personal details, the username or a required consent decision is missing.</summary>
    public sealed record StepRequired : CompletionOutcome;

    /// <summary>A saved consent decision refers to a document that a newer material version replaced.</summary>
    public sealed record ConsentOutdated : CompletionOutcome;

    /// <summary>The saved username was taken or held since it was chosen. Other saved steps remain.</summary>
    public sealed record UsernameUnavailable : CompletionOutcome;

    /// <summary>
    /// The verified email address or phone number now belongs to another account, or the Google or Apple identity is
    /// linked to one.
    /// </summary>
    public sealed record IdentityConflict : CompletionOutcome;

    /// <summary>
    /// A verified contact belonged to a banned person. A manager has to look at it, and the person can ask for that.
    /// Nothing was saved.
    /// </summary>
    public sealed record ReviewRequired(SignUpReviewState State) : CompletionOutcome
    {
        /// <summary>The stable code of where the review stands.</summary>
        public string StateCode => BanRecordRules.Code(State);
    }

    /// <summary>A password was sent for a Google or Apple sign-up, which has none. Nothing was saved.</summary>
    public sealed record PasswordNotAccepted : CompletionOutcome;

    /// <summary>The password does not meet the published rules. Nothing was saved.</summary>
    public sealed record PasswordRejected(PasswordProblem Problem) : CompletionOutcome;

    /// <summary>
    /// The account exists. The draft and its credential are gone. <paramref name="Email"/> is the account's verified
    /// address, and null for a phone sign-up or a provider sign-up without a verified address.
    /// </summary>
    public sealed record Completed(Guid AccountId, string? Email, string Username) : CompletionOutcome;
}
