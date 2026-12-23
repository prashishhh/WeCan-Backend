using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Login.SignIn;

/// <summary>Checks a password against the account that owns a verified email address.</summary>
public interface IPasswordCredentials
{
    /// <summary>
    /// Finds the account by the address's lookup key and checks the password. When no account or no password exists,
    /// the implementation still spends the same work on a hash, so the answer takes about as long either way.
    /// </summary>
    /// <param name="emailLookupKey">The case-insensitive lookup key of a well-formed address.</param>
    /// <param name="password">The submitted password.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    Task<PasswordCheck> CheckAsync(string emailLookupKey, string password, CancellationToken cancellationToken);
}

/// <summary>The result of a password check.</summary>
public abstract record PasswordCheck
{
    private PasswordCheck() { }

    /// <summary>No account uses the address as a verified email, or the account has no password.</summary>
    /// <param name="UserId">The account, when one owns the address but has no password; otherwise null.</param>
    public sealed record NoMatch(Guid? UserId) : PasswordCheck;

    /// <summary>An account owns the address, and the password is wrong.</summary>
    public sealed record WrongPassword(Guid UserId) : PasswordCheck;

    /// <summary>The password is correct.</summary>
    /// <param name="UserId">The account identifier.</param>
    /// <param name="Status">The account's lifecycle state, which decides whether it may sign in.</param>
    public sealed record Matched(Guid UserId, AccountStatus Status) : PasswordCheck;
}
