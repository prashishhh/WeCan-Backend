namespace WeCan.Application.Features.Login.CompleteSessionConfirmation;

/// <summary>The outcome of redeeming the code of a confirmation.</summary>
public abstract record CompleteSessionConfirmationResult
{
    private CompleteSessionConfirmationResult() { }

    /// <summary>The session is confirmed.</summary>
    /// <param name="Until">Until when the session counts as recently signed in.</param>
    public sealed record Confirmed(DateTimeOffset Until) : CompleteSessionConfirmationResult;

    /// <summary>The code is malformed, unknown, used, expired or foreign, or its verifier is wrong.</summary>
    public sealed record Rejected : CompleteSessionConfirmationResult;

    /// <summary>The caller has no device session or the account is not active.</summary>
    public sealed record Forbidden : CompleteSessionConfirmationResult;
}
