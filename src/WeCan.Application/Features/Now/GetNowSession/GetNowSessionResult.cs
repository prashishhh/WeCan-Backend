using WeCan.Application.Features.Now.Sessions;

namespace WeCan.Application.Features.Now.GetNowSession;

/// <summary>The outcome of opening one session. Contains no HTTP types.</summary>
public abstract record GetNowSessionResult
{
    private GetNowSessionResult() { }

    /// <summary>The session, as the list shows it.</summary>
    public sealed record Found(NowCard Card) : GetNowSessionResult;

    /// <summary>The caller has to finish their own setup first. Holds the codes of the empty fields.</summary>
    public sealed record Incomplete(IReadOnlyList<string> Missing) : GetNowSessionResult;

    /// <summary>The caller does not find this session now, or WE CAN NOW is switched off.</summary>
    public sealed record NotFound : GetNowSessionResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : GetNowSessionResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : GetNowSessionResult;
}
