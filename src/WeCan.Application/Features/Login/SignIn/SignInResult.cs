using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Users.AccountPage;

namespace WeCan.Application.Features.Login.SignIn;

/// <summary>The outcome of a sign-in step on the sign-in page. Contains no HTTP types.</summary>
public abstract record SignInResult
{
    private SignInResult() { }

    /// <summary>The device is signed in. The caller issues an authorization code for this session.</summary>
    /// <param name="UserId">The account identifier, used as the token subject.</param>
    /// <param name="SessionId">The device session, carried in the tokens.</param>
    /// <param name="AuthorizationId">The token server authorization that holds the session's tokens.</param>
    public sealed record SignedIn(Guid UserId, Guid SessionId, string AuthorizationId) : SignInResult;

    /// <summary>
    /// The address is unknown, malformed or has no password, or the password is wrong. Every case looks the same.
    /// </summary>
    public sealed record InvalidCredentials : SignInResult;

    /// <summary>
    /// The password matched, but the account may not sign in in its current state. Only shown after a correct
    /// password, so it reveals nothing to someone who does not know it.
    /// </summary>
    public sealed record AccountUnavailable : SignInResult;

    /// <summary>
    /// The sign-in was correct, but the account is suspended or banned. No session started. The page tells the rule and
    /// the end, and offers an appeal and the deletion of the account.
    /// </summary>
    public sealed record Restricted(AccountPageVisit Visit) : SignInResult;

    /// <summary>Too many attempts for this address or from this network. Nothing was checked.</summary>
    /// <param name="RetryAfter">How long until the limit's window ends.</param>
    public sealed record Limited(TimeSpan RetryAfter) : SignInResult;

    /// <summary>
    /// The password was right, but five devices are signed in. The person may choose one to sign out with the
    /// single-use selection token, for a few minutes.
    /// </summary>
    /// <param name="SelectionToken">The bearer token for the choice. Returned once; only its hash is stored.</param>
    /// <param name="Sessions">The devices that may be signed out.</param>
    public sealed record DeviceLimitReached(string SelectionToken, IReadOnlyList<ActiveSession> Sessions)
        : SignInResult;

    /// <summary>
    /// The choice of a device to sign out, to keep an account pending deletion or to reactivate a deactivated account
    /// was already used or has expired. Nothing changed.
    /// </summary>
    public sealed record SelectionExpired : SignInResult;

    /// <summary>
    /// The sign-in was correct, but the account is pending deletion. No session started. The person may keep the
    /// account with the single-use choice token for a few minutes; signing in alone never cancels a deletion.
    /// </summary>
    /// <param name="CancelToken">The bearer token for the choice. Returned once; only its hash is stored.</param>
    /// <param name="DeletesAt">When the deletion completes.</param>
    public sealed record DeletionPending(string CancelToken, DateTimeOffset DeletesAt) : SignInResult
    {
        /// <summary>Keeps the token out of any log line that formats the result.</summary>
        public override string ToString() => nameof(DeletionPending);
    }

    /// <summary>
    /// The sign-in was correct, but the account is deactivated. No session started. The person may reactivate the
    /// account with the single-use choice token for a few minutes; signing in alone never reactivates it.
    /// </summary>
    /// <param name="ReactivationToken">The bearer token for the choice. Returned once; only its hash is stored.</param>
    public sealed record Deactivated(string ReactivationToken) : SignInResult
    {
        /// <summary>Keeps the token out of any log line that formats the result.</summary>
        public override string ToString() => nameof(Deactivated);
    }
}
