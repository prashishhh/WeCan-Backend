namespace WeCan.Application.Features.Login.StartSessionConfirmation;

/// <summary>The outcome of starting a confirmation.</summary>
public abstract record StartSessionConfirmationResult
{
    private StartSessionConfirmationResult() { }

    /// <summary>The confirmation waits for its person.</summary>
    /// <param name="Confirmation">The value the app opens the sign-in page with. Returned once.</param>
    /// <param name="ExpiresAt">When it stops working.</param>
    public sealed record Started(string Confirmation, DateTimeOffset ExpiresAt) : StartSessionConfirmationResult
    {
        /// <summary>Keeps the value out of any log line that formats the result.</summary>
        public override string ToString() => nameof(Started);
    }

    /// <summary>The caller has no device session or the account is not active.</summary>
    public sealed record Forbidden : StartSessionConfirmationResult;
}
