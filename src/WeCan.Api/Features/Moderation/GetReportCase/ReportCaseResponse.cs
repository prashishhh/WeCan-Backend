using WeCan.Application.Features.Moderation.Photos;
using WeCan.Application.Features.Moderation.ReportCases;

namespace WeCan.Api.Features.Moderation.GetReportCase;

/// <summary>All reports about one record.</summary>
/// <param name="CaseId">The case.</param>
/// <param name="TargetType">The kind of record: profile, connection_request, message, photo, now_session, now_invitation, activity or community.</param>
/// <param name="TargetId">The record.</param>
/// <param name="Person">The person responsible for it.</param>
/// <param name="Urgent">Whether a person should look at it within one hour.</param>
/// <param name="Critical">Whether somebody may be in danger now. It comes before everything else.</param>
/// <param name="EvidenceRestricted">Whether it may show the abuse of a child. Notes, copies and photos are then empty for everybody but a manager.</param>
/// <param name="OpenedAt">When the first report arrived, in UTC.</param>
/// <param name="DueAt">When somebody should have decided it, or looked at it when it is urgent, in UTC.</param>
/// <param name="ClosedAt">When it was decided, or null while it is open.</param>
/// <param name="Outcome">no_action, content_removed or account_action, or null while it is open.</param>
/// <param name="ReportCount">How many reports it has. Sent back when the case is dismissed.</param>
/// <param name="Reports">The newest 50 reports.</param>
/// <param name="Photos">The photos named in the copies, also when the person took them away since.</param>
public sealed record ReportCaseResponse(Guid CaseId, string TargetType, Guid TargetId, ReviewedPersonResponse Person,
    bool Urgent, bool Critical, bool EvidenceRestricted, DateTimeOffset OpenedAt, DateTimeOffset DueAt, DateTimeOffset? ClosedAt, string? Outcome,
    int ReportCount, IReadOnlyList<ReviewedReportResponse> Reports,
    IReadOnlyList<ReviewedPhotoResponse> Photos)
{
    /// <summary>Maps the application's case to the contract.</summary>
    internal static ReportCaseResponse From(ReportCase found, IReadOnlyList<ReviewedPhoto> photos) => new(
        found.Id, found.TargetCode, found.TargetId,
        ReviewedPersonResponse.From(found.Subject), found.UrgentSince is not null, found.IsCritical,
        found.IsRestricted, found.OpenedAt, found.DueAt, found.ClosedAt,
        found.OutcomeCode, found.ReportCount,
        [.. found.Reports.Select(report => new ReviewedReportResponse(report.Id, report.ReporterId,
            report.ReporterUsername, report.ReasonCode, report.Note,
            report.Copy is { } copy
                ? new ReportedCopyResponse(copy.DisplayName, copy.Username, copy.Bio, copy.Introduction, copy.Note,
                    copy.Title, copy.Description, copy.Details, copy.Text, copy.SentAt, copy.Photos ?? [],
                    copy.Cover)
                : null,
            report.At))],
        [.. photos.Select(ReviewedPhotoResponse.From)]);
}

/// <summary>One report.</summary>
/// <param name="ReportId">The report.</param>
/// <param name="ReporterId">Who sent it. The reported person never learns this.</param>
/// <param name="ReporterUsername">Their username, or null once their account is deleted.</param>
/// <param name="Reason">harassment, impersonation, scam, unsafe_activity, objectionable_content, under_age, self_harm, child_abuse or threat.</param>
/// <param name="Note">What they added, or null. It is removed 12 months after the decision.</param>
/// <param name="Copy">What the record said when it was reported. It is removed 12 months after the decision.</param>
/// <param name="CreatedAt">When, in UTC.</param>
public sealed record ReviewedReportResponse(Guid ReportId, Guid ReporterId, string? ReporterUsername, string Reason,
    string? Note, ReportedCopyResponse? Copy, DateTimeOffset CreatedAt);

/// <summary>The copied text. Which members are set depends on the kind of record.</summary>
/// <param name="DisplayName">The person's display name.</param>
/// <param name="Username">Their username.</param>
/// <param name="Bio">The bio of a profile.</param>
/// <param name="Introduction">The introduction of a connection request.</param>
/// <param name="Note">The note of a WE CAN NOW session or invitation.</param>
/// <param name="Title">The title of an activity, or the name of a community.</param>
/// <param name="Description">Its description.</param>
/// <param name="Details">The meeting place and note about costs of an activity, or the rules of a community.</param>
/// <param name="Text">The text of a message.</param>
/// <param name="SentAt">When the message was sent, in UTC.</param>
/// <param name="PhotoIds">The photos that were shown, or the one that was reported.</param>
/// <param name="CoverId">The cover of an event or community that was shown, also in photos, or null.</param>
public sealed record ReportedCopyResponse(string? DisplayName, string? Username, string? Bio, string? Introduction,
    string? Note, string? Title, string? Description, string? Details, string? Text, DateTimeOffset? SentAt,
    IReadOnlyList<Guid> PhotoIds, Guid? CoverId);
