using WeCan.Application.Features.Moderation.WaitingList;

namespace WeCan.Api.Features.Moderation.ListReviewQueue;

/// <summary>The start of the list of what waits for staff.</summary>
/// <param name="Items">At most 50: the critical ones first, then the urgent ones, then by how long they wait.</param>
/// <param name="Waiting">How many items the caller can work on in all.</param>
/// <param name="ForOthers">How many items only somebody else on the team may take.</param>
public sealed record ReviewQueueResponse(IReadOnlyList<ReviewQueueItemResponse> Items, int Waiting, int ForOthers)
{
    /// <summary>Maps the application's list to the contract.</summary>
    internal static ReviewQueueResponse From(WaitingWork work) => new(
        [.. work.Items.Select(item => new ReviewQueueItemResponse(item.KindCode, item.ItemId, item.TargetCode,
            item.SubjectId, item.Username, item.UrgentSince is not null, item.IsCritical, item.Since,
            item.DueAt))],
        work.Waiting, work.ForOthers);
}

/// <summary>One thing that waits.</summary>
/// <param name="Type">What it is: report_case, photo, content_check for a community before others see it, ownerless_community for a read-only one that needs an owner, place for one that was reported or whose source says something new, appeal against a suspension or ban, or sign_up_review for a sign-up or a new account that matches a banned person.</param>
/// <param name="ItemId">The case, the photo, the check, the community, the place, the appeal or the match.</param>
/// <param name="TargetType">The kind of record that was reported: profile, connection_request, message, photo, now_session, now_invitation, activity or community. For a check, a community without an owner and a place, what it is. Null for a photo, an appeal and a match.</param>
/// <param name="UserId">The person it is about, or null for a place.</param>
/// <param name="Username">Their username, or null once the account is deleted.</param>
/// <param name="Urgent">Whether it comes before everything that is not urgent.</param>
/// <param name="Critical">Whether somebody may be in danger now. It comes before everything else.</param>
/// <param name="WaitingSince">Since when it waits, in UTC.</param>
/// <param name="DueAt">24 hours later, or one hour after it became urgent. The dashboard marks what comes close.</param>
public sealed record ReviewQueueItemResponse(string Type, Guid ItemId, string? TargetType, Guid? UserId,
    string? Username, bool Urgent, bool Critical, DateTimeOffset WaitingSince, DateTimeOffset DueAt);
