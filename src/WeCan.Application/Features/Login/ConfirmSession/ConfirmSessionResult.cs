namespace WeCan.Application.Features.Login.ConfirmSession;

/// <summary>The outcome of a step on the page that confirms who is using a session.</summary>
public abstract record ConfirmSessionResult
{
    private ConfirmSessionResult() { }

    /// <summary>The confirmation waits for a proof. The page is shown.</summary>
    public sealed record Open : ConfirmSessionResult;

    /// <summary>The person is the holder of the session's account.</summary>
    /// <param name="Code">The one-time code for the app's return address.</param>
    public sealed record Confirmed(string Code) : ConfirmSessionResult
    {
        /// <summary>Keeps the code out of any log line that formats the result.</summary>
        public override string ToString() => nameof(Confirmed);
    }

    /// <summary>
    /// The confirmation is unknown, used, replaced or expired, its session ended, or the account changed since.
    /// </summary>
    public sealed record Expired : ConfirmSessionResult;

    /// <summary>The address or number is unknown or malformed, or the password is wrong.</summary>
    public sealed record InvalidCredentials : ConfirmSessionResult;

    /// <summary>The proof is right but belongs to another account, or to none. Nothing changed.</summary>
    public sealed record OtherAccount : ConfirmSessionResult;

    /// <summary>Too many attempts for this address or from this network. Nothing was checked.</summary>
    /// <param name="RetryAfter">How long until the limit's window ends.</param>
    public sealed record Limited(TimeSpan RetryAfter) : ConfirmSessionResult;
}
