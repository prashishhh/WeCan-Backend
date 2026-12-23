using WeCan.Application.Features.Registration.CompleteRegistration;

namespace WeCan.Application.Features.Login.AddPassword;

/// <summary>
/// Adds a first password to an account made with Google or Apple, in one transaction that rechecks the account, the
/// calling session and that no password exists yet under the account's row lock.
/// </summary>
public interface IPasswordAdditions
{
    /// <summary>Checks the password with the sign-up rules, then stores its hash.</summary>
    /// <param name="userId">The caller's account.</param>
    /// <param name="sessionId">The calling device session, which must still be live.</param>
    /// <param name="signedInSince">The session must have started at or after this time.</param>
    /// <param name="password">The new password, never logged or stored in clear.</param>
    /// <param name="now">The time of the change.</param>
    /// <param name="cancellationToken">Cancels the change before it commits.</param>
    Task<PasswordAdditionOutcome> AddAsync(Guid userId, Guid sessionId, DateTimeOffset signedInSince, string password,
        DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>The outcome of adding a password in the database.</summary>
public abstract record PasswordAdditionOutcome
{
    private PasswordAdditionOutcome() { }

    /// <summary>The password was stored. Email is the confirmed address that gets the notice, or null.</summary>
    public sealed record Added(string? Email) : PasswordAdditionOutcome;

    /// <summary>The calling session signed in too long ago. Nothing changed.</summary>
    public sealed record SignInTooOld : PasswordAdditionOutcome;

    /// <summary>The account already has a password; changing one is done by a reset. Nothing changed.</summary>
    public sealed record AlreadySet : PasswordAdditionOutcome;

    /// <summary>
    /// The account has no confirmed email address or phone number to type at sign-in, so a password could never be
    /// used. Nothing changed.
    /// </summary>
    public sealed record NoSignInContact : PasswordAdditionOutcome;

    /// <summary>The password breaks a sign-up rule. Nothing changed.</summary>
    public sealed record Rejected(PasswordProblem Problem) : PasswordAdditionOutcome;

    /// <summary>The account is not active or the session has ended. Nothing changed.</summary>
    public sealed record Unavailable : PasswordAdditionOutcome;
}
