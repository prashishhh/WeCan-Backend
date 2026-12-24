namespace WeCan.Application.Features.Now.PauseNowSession;

/// <summary>The outcome of pausing a session. Contains no HTTP types.</summary>
public abstract record PauseNowSessionResult
{
    private PauseNowSessionResult() { }

    /// <summary>The session is hidden, now or already.</summary>
    public sealed record Paused : PauseNowSessionResult;

    /// <summary>The session is over. Nothing changed.</summary>
    public sealed record Ended : PauseNowSessionResult;

    /// <summary>An invitation is accepted, so the session is hidden already. Nothing changed.</summary>
    public sealed record Matched : PauseNowSessionResult;

    /// <summary>The caller has no such session, or WE CAN NOW is switched off.</summary>
    public sealed record NotFound : PauseNowSessionResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : PauseNowSessionResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : PauseNowSessionResult;
}
