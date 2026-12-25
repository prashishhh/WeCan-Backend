using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.BanRecords;

/// <summary>What is kept after a ban, and the matches with it, on the moderation role.</summary>
public interface IBanRecords
{
    /// <summary>
    /// Returns a match that waits, or null when it was decided, the ban ended, or the caller may not handle these people.
    /// Opening it is recorded.
    /// </summary>
    Task<SignUpReview?> OpenAsync(Guid staffId, Guid reviewId, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Answers a match. It never changes the account of the person who signed up.</summary>
    Task<DecisionOutcome> DecideAsync(Guid reviewId, SignUpReviewAnswer answer, StaffDecision decision,
        CancellationToken cancellationToken);

    /// <summary>Removes every ban whose time is over with its codes and reviews. Returns how many.</summary>
    Task<int> RemoveExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Empties the words of people whose review was decided before a time. Returns how many.</summary>
    Task<int> RemoveTextsAsync(DateTimeOffset decidedBefore, CancellationToken cancellationToken);

    /// <summary>
    /// Removes closed reports, ended restrictions, and restrictions of deleted accounts, from before a time. Returns how
    /// many.
    /// </summary>
    Task<int> RemoveOldAsync(DateTimeOffset before, CancellationToken cancellationToken);
}

/// <summary>A match with a banned person as staff see it. It holds no contact and no name.</summary>
/// <param name="Id">The review.</param>
/// <param name="AccountId">
/// The new account with a banned person's phone number, or null for a sign-up that was stopped.
/// </param>
/// <param name="MatchedKinds">What matched.</param>
/// <param name="Ban">The ban.</param>
/// <param name="KeptUntil">When the match is forgotten.</param>
/// <param name="Explanation">What the person wrote, or null for a new account.</param>
/// <param name="SentAt">Since when it waits.</param>
/// <param name="BannedBy">Who banned the earlier account, or null.</param>
/// <param name="Reason">Why, in the words written for the team, or null.</param>
/// <param name="WasOwnDecision">Whether the caller banned the earlier account.</param>
public sealed record SignUpReview(Guid Id, Guid? AccountId, IReadOnlyList<BanIdentifierKind> MatchedKinds,
    Accounts.AccountRestriction Ban, DateTimeOffset KeptUntil, string? Explanation, DateTimeOffset SentAt,
    string? BannedBy, string? Reason, bool WasOwnDecision)
{
    /// <summary>The stable codes of what matched.</summary>
    public IReadOnlyList<string> Matched => [.. MatchedKinds.Select(BanRecordRules.Code)];

    /// <summary>Until when the team should have answered (decision C22).</summary>
    public DateTimeOffset DueAt => ModerationRules.DueAt(SentAt, urgentSince: null);
}
