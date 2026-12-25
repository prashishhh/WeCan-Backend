using WeCan.Application.Features.Moderation.ActionRecord;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Moderation.ListStaffActions;

/// <summary>One page of the record of staff actions.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record StaffActionListResponse(IReadOnlyList<StaffActionResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static StaffActionListResponse From(Page<RecordedAction> page) => new(
        [.. page.Items.Select(item => new StaffActionResponse(item.Id, item.KindCode, item.StaffId, item.StaffName,
            item.SubjectStaffName, item.SubjectUserId, item.SubjectUsername, item.CaseId, item.RuleCode, item.EndsAt,
            item.Word, item.PhotoId, item.RefusalCode, item.RecordTypeCode, item.RecordId,
            item.FeatureCode, item.Reason, item.At))],
        page.Next?.Encode());
}

/// <summary>One recorded action.</summary>
/// <param name="ActionId">The record.</param>
/// <param name="Action">What was done, for example account_suspended, staff_invited or banned_word_added. Later features add more.</param>
/// <param name="StaffId">Who did it, or null for the server command.</param>
/// <param name="StaffName">Their name.</param>
/// <param name="SubjectStaffName">The member of the team it was done to, or null.</param>
/// <param name="UserId">The person it was done to, or null.</param>
/// <param name="Username">Their username, or null once the account is deleted.</param>
/// <param name="CaseId">The report case it answered, or null.</param>
/// <param name="Rule">The broken rule, or null.</param>
/// <param name="EndsAt">Until when a suspension was set, in UTC.</param>
/// <param name="Word">The banned word it added or removed, or null.</param>
/// <param name="PhotoId">The photo it was about, or null.</param>
/// <param name="Refusal">Why the photo was refused: not_yourself, unclear, objectionable or contact_details, or null.</param>
/// <param name="RecordType">What kind of record it was about: community for a check and for naming an owner, or null.</param>
/// <param name="RecordId">That record, or null.</param>
/// <param name="Feature">The feature it opened or closed, or null.</param>
/// <param name="Reason">Why. For refused content, what its owner was told. Signing in, setting up, checking a photo and approving content have none.</param>
/// <param name="CreatedAt">When, in UTC.</param>
public sealed record StaffActionResponse(Guid ActionId, string Action, Guid? StaffId, string? StaffName,
    string? SubjectStaffName, Guid? UserId, string? Username, Guid? CaseId, string? Rule, DateTimeOffset? EndsAt,
    string? Word, Guid? PhotoId, string? Refusal, string? RecordType, Guid? RecordId,
    string? Feature, string? Reason, DateTimeOffset CreatedAt);
