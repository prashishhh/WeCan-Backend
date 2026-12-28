namespace WeCan.Application.Features.Now.ExtendNowSession;

/// <summary>The outcome of making a session longer. Contains no HTTP types.</summary>
public abstract record ExtendNowSessionResult
{
    private ExtendNowSessionResult() { }

    /// <summary>The session has the wanted length, now or already.</summary>
    public sealed record Extended(DateTimeOffset EndsAt) : ExtendNowSessionResult;

    /// <summary>The length is not one that a session can have.</summary>
    public sealed record Invalid : ExtendNowSessionResult;

    /// <summary>It is longer already, and a session is never made shorter. Nothing changed.</summary>
    public sealed record NotLonger : ExtendNowSessionResult;

    /// <summary>The session is over. Nothing changed.</summary>
    public sealed record Ended : ExtendNowSessionResult;

    /// <summary>The caller has no such session, or WE CAN NOW is switched off.</summary>
    public sealed record NotFound : ExtendNowSessionResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ExtendNowSessionResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ExtendNowSessionResult;
}
