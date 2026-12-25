using WeCan.Application.Features.Now.Sessions;

namespace WeCan.Application.Features.Now.GetOwnNow;

/// <summary>The outcome of reading the caller's own session. Contains no HTTP types.</summary>
public abstract record GetOwnNowResult
{
    private GetOwnNowResult() { }

    /// <summary>The open session, if there is one, and the last choices.</summary>
    public sealed record Found(OwnNow Own) : GetOwnNowResult;

    /// <summary>WE CAN NOW is switched off.</summary>
    public sealed record NotFound : GetOwnNowResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : GetOwnNowResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : GetOwnNowResult;
}
