namespace WeCan.Application.Features.Now.ResumeNowSession;

/// <summary>The outcome of showing a session again. Contains no HTTP types.</summary>
public abstract record ResumeNowSessionResult
{
    private ResumeNowSessionResult() { }

    /// <summary>Others see the session, now or already.</summary>
    public sealed record Shown : ResumeNowSessionResult;

    /// <summary>The session is over. Nothing changed.</summary>
    public sealed record Ended : ResumeNowSessionResult;

    /// <summary>The caller has no such session, or WE CAN NOW is switched off.</summary>
    public sealed record NotFound : ResumeNowSessionResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ResumeNowSessionResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ResumeNowSessionResult;
}
