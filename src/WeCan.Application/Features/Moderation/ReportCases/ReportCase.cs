using WeCan.Application.Features.Moderation.Photos;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Moderation.ReportCases;

/// <summary>All reports about one record.</summary>
/// <param name="Id">The case.</param>
/// <param name="Target">The kind of record.</param>
/// <param name="TargetId">The record.</param>
/// <param name="Subject">The person responsible for it.</param>
/// <param name="IsCritical">Whether somebody may be in danger now.</param>
/// <param name="UrgentSince">Since when it comes first, or null.</param>
/// <param name="IsRestricted">
/// Whether it may show the abuse of a child. Only a manager sees its notes, copies and photos.
/// </param>
/// <param name="OpenedAt">When the first report arrived.</param>
/// <param name="ClosedAt">When it was decided, or null while it is open.</param>
/// <param name="Outcome">How it was decided, or null while it is open.</param>
/// <param name="ReportCount">How many reports it has.</param>
/// <param name="Reports">The newest reports.</param>
/// <param name="Photos">The photos that the reports copied, while their files are kept.</param>
public sealed record ReportCase(Guid Id, ReportTarget Target, Guid TargetId, ReviewedPerson Subject, bool IsCritical,
    DateTimeOffset? UrgentSince, bool IsRestricted, DateTimeOffset OpenedAt, DateTimeOffset? ClosedAt, ReportCaseOutcome? Outcome, int ReportCount,
    IReadOnlyList<ReviewedReport> Reports, IReadOnlyList<StoredPhoto> Photos)
{
    /// <summary>The stable code of the kind of record.</summary>
    public string TargetCode => ReportCodes.Code(Target);

    /// <summary>The stable code of the outcome, or null.</summary>
    public string? OutcomeCode => Outcome is { } outcome ? ModerationRules.Code(outcome) : null;

    /// <summary>Until when it should be handled, or looked at when it is urgent (decisions C22 and C43).</summary>
    public DateTimeOffset DueAt => ModerationRules.DueAt(OpenedAt, UrgentSince);
}

/// <summary>A person as staff see them. Contacts and the birth date are left out.</summary>
/// <param name="Id">The account.</param>
/// <param name="Username">The username, or null once the account is deleted.</param>
/// <param name="DisplayName">The display name, or null once the account is deleted.</param>
/// <param name="Status">The state of the account.</param>
public sealed record ReviewedPerson(Guid Id, string? Username, string? DisplayName, AccountStatus Status)
{
    /// <summary>The stable code of the state.</summary>
    public string StatusCode => ModerationRules.Code(Status);
}

/// <summary>One report.</summary>
/// <param name="Id">The report.</param>
/// <param name="ReporterId">Who sent it. The reported person never learns this.</param>
/// <param name="ReporterUsername">Their username, or null once their account is deleted.</param>
/// <param name="Reason">Why.</param>
/// <param name="Note">What they added, until twelve months after the decision.</param>
/// <param name="Copy">What the record said when it was reported, until twelve months after the decision.</param>
/// <param name="At">When.</param>
public sealed record ReviewedReport(Guid Id, Guid ReporterId, string? ReporterUsername, ReportReason Reason,
    string? Note, ReportedCopy? Copy, DateTimeOffset At)
{
    /// <summary>The stable code of the reason.</summary>
    public string ReasonCode => ReportCodes.Code(Reason);
}

/// <summary>
/// The copied text of a reported record. Which members are set depends on the kind of record. The names match the
/// members that <c>wecan.report_target</c> writes.
/// </summary>
/// <param name="DisplayName">The person's display name.</param>
/// <param name="Username">Their username.</param>
/// <param name="Bio">The bio of a profile.</param>
/// <param name="Introduction">The introduction of a connection request.</param>
/// <param name="Note">The note of a WE CAN NOW session or invitation.</param>
/// <param name="Title">The title of an activity, or the name of a community.</param>
/// <param name="Description">Its description.</param>
/// <param name="Details">The meeting place and note about costs of an activity, or the rules of a community.</param>
/// <param name="Text">The text of a message.</param>
/// <param name="SentAt">When the message was sent.</param>
/// <param name="Photos">The photos of a profile that were shown, or the one that was reported.</param>
/// <param name="Cover">The cover of an event or community that was shown.</param>
public sealed record ReportedCopy(string? DisplayName, string? Username, string? Bio, string? Introduction,
    string? Note, string? Title, string? Description, string? Details, string? Text, DateTimeOffset? SentAt,
    IReadOnlyList<Guid>? Photos, Guid? Cover);
