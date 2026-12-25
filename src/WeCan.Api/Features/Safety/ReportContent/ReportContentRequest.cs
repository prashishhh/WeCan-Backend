using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Safety.ReportContent;

/// <summary>A report to WeCan's staff. The reporting account is always the caller's own.</summary>
/// <param name="TargetType">What is reported: profile, connection_request, message, photo, now_session, now_invitation, activity or community.</param>
/// <param name="TargetId">Its identifier. A profile is named by the person's user identifier.</param>
/// <param name="Reason">
/// harassment, impersonation, scam, unsafe_activity, objectionable_content, under_age, self_harm, child_abuse, threat or
/// incorrect_place_data.
/// </param>
/// <param name="Note">Optional words for the staff, up to 500 characters.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportContentRequest(
    [property: JsonRequired] string TargetType,
    [property: JsonRequired] Guid TargetId,
    [property: JsonRequired] string Reason,
    string? Note = null);
