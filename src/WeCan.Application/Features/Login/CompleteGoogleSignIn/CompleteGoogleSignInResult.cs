namespace WeCan.Application.Features.Login.CompleteGoogleSignIn;

/// <summary>The result of accepting Google's answer.</summary>
public abstract record CompleteGoogleSignInResult
{
    private CompleteGoogleSignInResult() { }

    /// <summary>
    /// The answer is stored. The browser carries <paramref name="Ticket"/> back to the authorization request.
    /// </summary>
    public sealed record Accepted(string Ticket, DateTimeOffset ExpiresAt) : CompleteGoogleSignInResult
    {
        /// <summary>Keeps the ticket out of any log line that formats the result.</summary>
        public override string ToString() => nameof(Accepted);
    }

    /// <summary>The answer lacks a usable identifier. Nothing was stored.</summary>
    public sealed record Invalid : CompleteGoogleSignInResult;
}
