namespace WeCan.Api.Features.Moderation.GetAccountNotice;

/// <summary>What staff decided about the caller.</summary>
/// <param name="NoticeId">The notice, which is the subject of the notification.</param>
/// <param name="Type">warning or content_removed.</param>
/// <param name="Rule">The broken rule: harassment, impersonation, scam, unsafe_activity, objectionable_content, under_age, child_abuse or threat.</param>
/// <param name="RemovedType">What was removed: profile, connection_request, message, photo, now_session, now_invitation, activity or community. Null for a warning.</param>
/// <param name="CreatedAt">When, in UTC.</param>
public sealed record AccountNoticeResponse(Guid NoticeId, string Type, string Rule, string? RemovedType,
    DateTimeOffset CreatedAt);
