namespace WeCan.Application.Features.Registration.CompleteRegistration;

/// <summary>Turns a finished draft into an account exactly once.</summary>
public interface IRegistrationCompletions
{
    /// <summary>
    /// In one transaction: locks the draft and its credential, rechecks every step, creates the account, profile and
    /// consent history, then removes the draft and with it the credential. Any failure leaves no account behind.
    /// </summary>
    Task<CompletionOutcome> CompleteAsync(RegistrationAccess access, string password,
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

    /// <summary>The verified email address or phone number now belongs to another account.</summary>
    public sealed record IdentityConflict : CompletionOutcome;

    /// <summary>The password does not meet the published rules. Nothing was saved.</summary>
    public sealed record PasswordRejected(PasswordProblem Problem) : CompletionOutcome;

    /// <summary>
    /// The account exists. The draft and its credential are gone. <paramref name="Email"/> is the verified address of
    /// an email sign-up and null for a phone sign-up, which has no address to welcome.
    /// </summary>
    public sealed record Completed(Guid AccountId, string? Email, string Username) : CompletionOutcome;
}
