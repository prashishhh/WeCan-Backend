using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.Photos;

namespace WeCan.Api.Features.Moderation.ReviewAccount;

/// <summary>An account with its history.</summary>
/// <param name="Person">The person.</param>
/// <param name="Bio">Their bio, or null.</param>
/// <param name="Visible">Whether they show their Discovery profile.</param>
/// <param name="Restriction">The suspension or ban in force, or null.</param>
/// <param name="Photos">Their photos that wait for a check or are approved, in order.</param>
/// <param name="Cases">The newest 50 report cases about them.</param>
/// <param name="Actions">The newest 50 decisions about them.</param>
public sealed record AccountReviewResponse(ReviewedPersonResponse Person, string? Bio, bool Visible,
    AccountRestrictionResponse? Restriction, IReadOnlyList<ReviewedPhotoResponse> Photos, IReadOnlyList<PastCaseResponse> Cases,
    IReadOnlyList<PastActionResponse> Actions)
{
    /// <summary>Maps the application's account to the contract.</summary>
    internal static AccountReviewResponse From(AccountReview account, IReadOnlyList<ReviewedPhoto> photos) => new(
        ReviewedPersonResponse.From(account.Person), account.Bio, account.IsVisible,
        account.Restriction is { } restriction
            ? AccountRestrictionResponse.From(restriction)
            : null,
        [.. photos.Select(ReviewedPhotoResponse.From)],
        [.. account.Cases.Select(past => new PastCaseResponse(past.Id, past.TargetCode, past.OpenedAt,
            past.OutcomeCode))],
        [.. account.Actions.Select(past => new PastActionResponse(past.KindCode, past.StaffName, past.RuleCode,
            past.RefusalCode, past.Reason, past.EndsAt, past.At))]);
}

/// <summary>A suspension or ban.</summary>
/// <param name="Type">suspension or ban.</param>
/// <param name="Rule">The broken rule.</param>
/// <param name="StartedAt">Since when, in UTC.</param>
/// <param name="EndsAt">When a suspension ends, in UTC, or null for a ban.</param>
public sealed record AccountRestrictionResponse(string Type, string Rule, DateTimeOffset StartedAt,
    DateTimeOffset? EndsAt)
{
    /// <summary>Maps the application's restriction to the contract.</summary>
    internal static AccountRestrictionResponse From(AccountRestriction restriction) => new(restriction.KindCode,
        restriction.RuleCode, restriction.StartedAt, restriction.EndsAt);
}

/// <summary>A case in the history of a person.</summary>
/// <param name="CaseId">The case.</param>
/// <param name="TargetType">The kind of record it is about.</param>
/// <param name="OpenedAt">When the first report arrived, in UTC.</param>
/// <param name="Outcome">no_action, content_removed or account_action, or null while it is open.</param>
public sealed record PastCaseResponse(Guid CaseId, string TargetType, DateTimeOffset OpenedAt, string? Outcome);

/// <summary>A decision in the history of a person.</summary>
/// <param name="Action">report_dismissed, content_removed, account_warned, account_suspended, account_banned, restriction_lifted, photo_approved, photo_refused or photo_removed.</param>
/// <param name="StaffName">Who decided.</param>
/// <param name="Rule">The broken rule, or null.</param>
/// <param name="Refusal">Why a photo was refused: not_yourself, unclear, objectionable or contact_details, or null.</param>
/// <param name="Reason">Why, for the team. Null for the check of a photo.</param>
/// <param name="EndsAt">Until when a suspension was set, in UTC.</param>
/// <param name="CreatedAt">When, in UTC.</param>
public sealed record PastActionResponse(string Action, string StaffName, string? Rule, string? Refusal, string? Reason,
    DateTimeOffset? EndsAt, DateTimeOffset CreatedAt);
