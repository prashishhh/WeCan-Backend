namespace WeCan.Application.Features.Login.SignIn;

/// <summary>The outcome of a password sign-in attempt. Contains no HTTP types.</summary>
public abstract record SignInResult
{
    private SignInResult() { }

    /// <summary>The password matched an active account. The caller may issue a sign-in code for it.</summary>
    /// <param name="UserId">The account identifier, used as the token subject.</param>
    public sealed record SignedIn(Guid UserId) : SignInResult;

    /// <summary>
    /// The address is unknown, malformed or has no password, or the password is wrong. Every case looks the same.
    /// </summary>
    public sealed record InvalidCredentials : SignInResult;

    /// <summary>
    /// The password matched, but the account may not sign in in its current state. Only shown after a correct
    /// password, so it reveals nothing to someone who does not know it.
    /// </summary>
    public sealed record AccountUnavailable : SignInResult;

    /// <summary>Too many attempts for this address or from this network. Nothing was checked.</summary>
    /// <param name="RetryAfter">How long until the limit's window ends.</param>
    public sealed record Limited(TimeSpan RetryAfter) : SignInResult;
}
