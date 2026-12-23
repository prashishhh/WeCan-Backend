using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Login.SignIn;

/// <summary>Checks a password against the account that owns a verified email address or phone number.</summary>
public interface IPasswordCredentials
{
    /// <summary>
    /// Finds the account whose verified contact matches the name and checks the password. When no account or no
    /// password exists, the implementation still spends the same work on a hash, so the answer takes about as long
    /// either way.
    /// </summary>
    /// <param name="name">A well-formed email address or phone number, in its lookup form.</param>
    /// <param name="password">The submitted password.</param>
    /// <param name="cancellationToken">Cancels the lookup.</param>
    Task<PasswordCheck> CheckAsync(LoginName name, string password, CancellationToken cancellationToken);
}

/// <summary>The result of a password check.</summary>
public abstract record PasswordCheck
{
    private PasswordCheck() { }

    /// <summary>No account has the name as a verified contact, or the account has no password.</summary>
    /// <param name="UserId">The account, when one owns the name but has no password; otherwise null.</param>
    public sealed record NoMatch(Guid? UserId) : PasswordCheck;

    /// <summary>An account owns the name, and the password is wrong.</summary>
    public sealed record WrongPassword(Guid UserId) : PasswordCheck;

    /// <summary>The password is correct.</summary>
    /// <param name="UserId">The account identifier.</param>
    /// <param name="Status">The account's lifecycle state, which decides whether it may sign in.</param>
    /// <param name="CredentialStamp">
    /// The account's security stamp when the password was checked. A password reset changes it, and a session is
    /// started only while it is unchanged, so a sign-in with the old password cannot finish after a reset.
    /// </param>
    public sealed record Matched(Guid UserId, AccountStatus Status, string? CredentialStamp) : PasswordCheck
    {
        /// <summary>Keeps the stamp out of any log line that formats the result.</summary>
        public override string ToString() => nameof(Matched);
    }
}
