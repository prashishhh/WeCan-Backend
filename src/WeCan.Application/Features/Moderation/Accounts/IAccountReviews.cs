using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Application.Features.Moderation.Photos;
using WeCan.Domain.Features.Media;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Moderation.Accounts;

/// <summary>Reads accounts for staff, on the moderation role.</summary>
public interface IAccountReviews
{
    /// <summary>The account with exactly this username, address or phone number, or null.</summary>
    Task<FoundAccount?> SearchAsync(Guid staffId, AccountSearch search, CancellationToken cancellationToken);

    /// <summary>Opens one account with its history and records who opened it.</summary>
    Task<AccountReviewOutcome> OpenAsync(Guid staffId, Guid userId, DateTimeOffset now,
        CancellationToken cancellationToken);
}

/// <summary>An account found by a search.</summary>
/// <param name="Person">The person.</param>
/// <param name="CanHandle">Whether the member of the team who asks may decide about them.</param>
public sealed record FoundAccount(ReviewedPerson Person, bool CanHandle);

/// <summary>The outcome of reading an account.</summary>
public abstract record AccountReviewOutcome
{
    private AccountReviewOutcome() { }

    /// <summary>The account.</summary>
    public sealed record Found(AccountReview Account) : AccountReviewOutcome;

    /// <summary>There is no such account.</summary>
    public sealed record NotFound : AccountReviewOutcome;

    /// <summary>Somebody else has to look at this account.</summary>
    public sealed record ConflictOfInterest : AccountReviewOutcome;
}

/// <summary>What staff see of an account.</summary>
/// <param name="Person">The person.</param>
/// <param name="Bio">Their bio, or null.</param>
/// <param name="IsVisible">Whether they show their profile to others.</param>
/// <param name="Restriction">The suspension or ban in force, or null.</param>
/// <param name="Photos">Their photos that wait or are approved, in order.</param>
/// <param name="Cases">The newest cases about them.</param>
/// <param name="Actions">The newest decisions about them.</param>
public sealed record AccountReview(ReviewedPerson Person, string? Bio, bool IsVisible,
    AccountRestriction? Restriction, IReadOnlyList<StoredPhoto> Photos, IReadOnlyList<PastCase> Cases,
    IReadOnlyList<PastAction> Actions);

/// <summary>A suspension or ban.</summary>
/// <param name="Kind">Which of the two.</param>
/// <param name="Rule">The broken rule.</param>
/// <param name="StartedAt">Since when.</param>
/// <param name="EndsAt">When a suspension ends, or null for a ban.</param>
public sealed record AccountRestriction(RestrictionKind Kind, ReportReason Rule, DateTimeOffset StartedAt,
    DateTimeOffset? EndsAt)
{
    /// <summary>The stable code of the kind.</summary>
    public string KindCode => ModerationRules.Code(Kind);

    /// <summary>The stable code of the rule.</summary>
    public string RuleCode => ReportCodes.Code(Rule);
}

/// <summary>A case in the history of a person.</summary>
public sealed record PastCase(Guid Id, ReportTarget Target, DateTimeOffset OpenedAt, ReportCaseOutcome? Outcome)
{
    /// <summary>The stable code of the kind of record.</summary>
    public string TargetCode => ReportCodes.Code(Target);

    /// <summary>The stable code of the outcome, or null while the case is open.</summary>
    public string? OutcomeCode => Outcome is { } outcome ? ModerationRules.Code(outcome) : null;
}

/// <summary>A decision in the history of a person.</summary>
/// <param name="Kind">What was done.</param>
/// <param name="StaffName">Who did it.</param>
/// <param name="Rule">The broken rule, or null.</param>
/// <param name="Refusal">Why a photo was refused, or null.</param>
/// <param name="Reason">Why, for the team only. Checking a photo has none.</param>
/// <param name="EndsAt">Until when a suspension was set.</param>
/// <param name="At">When.</param>
public sealed record PastAction(StaffActionKind Kind, string StaffName, ReportReason? Rule, PhotoRefusal? Refusal,
    string? Reason, DateTimeOffset? EndsAt, DateTimeOffset At)
{
    /// <summary>The stable code of the action.</summary>
    public string KindCode => StaffRules.Code(Kind);

    /// <summary>The stable code of the rule, or null.</summary>
    public string? RuleCode => Rule is { } rule ? ReportCodes.Code(rule) : null;

    /// <summary>The stable code of the refusal, or null.</summary>
    public string? RefusalCode => Refusal is { } refusal ? PhotoRules.Code(refusal) : null;
}
