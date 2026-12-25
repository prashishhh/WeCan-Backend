using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Media;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Moderation.ActionRecord;

/// <summary>Reads the record of staff actions, on the moderation role. Nobody can change it.</summary>
public interface IStaffActionRecord
{
    /// <summary>One page, the newest first.</summary>
    /// <param name="managerId">Who asks. Actions about the manager's own WeCan account are left out.</param>
    /// <param name="by">Only the actions of this member of the team, or null for all.</param>
    /// <param name="page">Which part.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<Page<RecordedAction>> ListAsync(Guid managerId, Guid? by, PageRequest page,
        CancellationToken cancellationToken);
}

/// <summary>One recorded action.</summary>
/// <param name="Id">The record.</param>
/// <param name="Kind">What was done.</param>
/// <param name="StaffId">Who did it, or null for the server command.</param>
/// <param name="StaffName">Their name.</param>
/// <param name="SubjectStaffName">The member of the team it was done to.</param>
/// <param name="SubjectUserId">The person it was done to.</param>
/// <param name="SubjectUsername">Their username, or null once the account is deleted.</param>
/// <param name="CaseId">The case it answered.</param>
/// <param name="Rule">The broken rule.</param>
/// <param name="EndsAt">Until when a suspension was set.</param>
/// <param name="Word">The banned word it added or removed.</param>
/// <param name="PhotoId">The photo it was about.</param>
/// <param name="Refusal">Why the photo was refused.</param>
/// <param name="Record">What kind of record it was about, when that is neither a case nor a photo.</param>
/// <param name="RecordId">That record.</param>
/// <param name="Feature">The feature it opened or closed.</param>
/// <param name="Reason">Why.</param>
/// <param name="At">When.</param>
public sealed record RecordedAction(Guid Id, StaffActionKind Kind, Guid? StaffId, string? StaffName,
    string? SubjectStaffName, Guid? SubjectUserId, string? SubjectUsername, Guid? CaseId, ReportReason? Rule,
    DateTimeOffset? EndsAt, string? Word, Guid? PhotoId, PhotoRefusal? Refusal, ReportTarget? Record,
    Guid? RecordId, DiscoveryFeature? Feature, string? Reason, DateTimeOffset At)
{
    /// <summary>The stable code of the action.</summary>
    public string KindCode => StaffRules.Code(Kind);

    /// <summary>The stable code of the rule, or null.</summary>
    public string? RuleCode => Rule is { } rule ? ReportCodes.Code(rule) : null;

    /// <summary>The stable code of the kind of record, or null.</summary>
    public string? RecordTypeCode => Record is { } record ? ReportCodes.Code(record) : null;

    /// <summary>The stable code of the feature, or null.</summary>
    public string? FeatureCode => Feature is { } feature ? DiscoveryFeatureCodes.Code(feature) : null;

    /// <summary>The stable code of the refusal, or null.</summary>
    public string? RefusalCode => Refusal is { } refusal ? PhotoRules.Code(refusal) : null;
}
