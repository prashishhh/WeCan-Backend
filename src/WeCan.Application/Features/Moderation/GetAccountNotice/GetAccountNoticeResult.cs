using WeCan.Application.Features.Moderation.Notices;

namespace WeCan.Application.Features.Moderation.GetAccountNotice;

/// <summary>The outcome of opening a notice from staff. Contains no HTTP types.</summary>
public abstract record GetAccountNoticeResult
{
    private GetAccountNoticeResult() { }

    /// <summary>The notice.</summary>
    public sealed record Found(AccountNotice Notice) : GetAccountNoticeResult;

    /// <summary>The caller has no such notice.</summary>
    public sealed record NotFound : GetAccountNoticeResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : GetAccountNoticeResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : GetAccountNoticeResult;
}
