using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;

namespace WeCan.Application.Features.Moderation.Notices;

/// <summary>What staff tell a person inside the app, on the notifications role.</summary>
public interface IAccountNotices
{
    /// <summary>One notice of this person.</summary>
    Task<AccountNoticeReading> FindAsync(Guid userId, Guid noticeId, CancellationToken cancellationToken);
}

/// <summary>The outcome of reading a notice.</summary>
public abstract record AccountNoticeReading
{
    private AccountNoticeReading() { }

    /// <summary>The notice.</summary>
    public sealed record Found(AccountNotice Notice) : AccountNoticeReading;

    /// <summary>There is no such notice for this person.</summary>
    public sealed record NotFound : AccountNoticeReading;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : AccountNoticeReading;
}

/// <summary>A warning, or the news that something was removed.</summary>
/// <param name="Id">The notice.</param>
/// <param name="Kind">Which of the two.</param>
/// <param name="Rule">The broken rule.</param>
/// <param name="Removed">The kind of record that was removed.</param>
/// <param name="At">When.</param>
public sealed record AccountNotice(Guid Id, AccountNoticeKind Kind, ReportReason Rule, ReportTarget? Removed,
    DateTimeOffset At)
{
    /// <summary>The stable code of the kind.</summary>
    public string KindCode => ModerationRules.Code(Kind);

    /// <summary>The stable code of the rule.</summary>
    public string RuleCode => ReportCodes.Code(Rule);

    /// <summary>The stable code of the removed record, or null.</summary>
    public string? RemovedCode => Removed is { } removed ? ReportCodes.Code(removed) : null;
}
