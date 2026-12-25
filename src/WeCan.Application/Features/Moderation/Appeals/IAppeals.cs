using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.Appeals;

/// <summary>Appeals against suspensions and bans, on the moderation role.</summary>
public interface IAppeals
{
    /// <summary>
    /// Returns an appeal that waits, or null when it was decided, the restriction ended, or the caller may not handle
    /// this person. Opening it is recorded like opening the account.
    /// </summary>
    Task<Appeal?> OpenAsync(Guid staffId, Guid appealId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Accepts an appeal, which ends the restriction, or refuses it.</summary>
    /// <param name="appealId">The appeal.</param>
    /// <param name="accept">Whether the restriction ends.</param>
    /// <param name="mayDecideBan">Whether the decider may decide about a ban.</param>
    /// <param name="decision">Who decides and why.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    Task<DecisionOutcome> DecideAsync(Guid appealId, bool accept, bool mayDecideBan, StaffDecision decision,
        CancellationToken cancellationToken);

    /// <summary>Empties the texts of appeals that were decided before a time. Returns how many.</summary>
    Task<int> RemoveTextsAsync(DateTimeOffset decidedBefore, CancellationToken cancellationToken);
}

/// <summary>An appeal as staff see it.</summary>
/// <param name="Id">The appeal.</param>
/// <param name="Person">Who asks.</param>
/// <param name="Restriction">What they ask about.</param>
/// <param name="Text">What they wrote.</param>
/// <param name="SentAt">When.</param>
/// <param name="DecidedBy">Who restricted the account.</param>
/// <param name="Reason">Why, in the words written for the team, or null.</param>
/// <param name="WasOwnDecision">Whether the caller restricted the account.</param>
public sealed record Appeal(Guid Id, ReviewedPerson Person, AccountRestriction Restriction, string Text,
    DateTimeOffset SentAt, string? DecidedBy, string? Reason, bool WasOwnDecision)
{
    /// <summary>Until when the team should have answered (decision C22).</summary>
    public DateTimeOffset DueAt => ModerationRules.DueAt(SentAt, urgentSince: null);
}
