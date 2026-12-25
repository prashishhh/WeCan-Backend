namespace WeCan.Application.Features.Now.EndNowSession;

/// <summary>The outcome of ending a session. Contains no HTTP types.</summary>
public abstract record EndNowSessionResult
{
    private EndNowSessionResult() { }

    /// <summary>The session is over, now or already.</summary>
    public sealed record Closed : EndNowSessionResult;

    /// <summary>The caller has no such session, or WE CAN NOW is switched off.</summary>
    public sealed record NotFound : EndNowSessionResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : EndNowSessionResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : EndNowSessionResult;
}
