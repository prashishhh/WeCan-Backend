using WeCan.Application.Features.Activities.Activities;

namespace WeCan.Api.Features.Activities.GetActivity;

/// <summary>An activity as the caller may see it.</summary>
/// <param name="Card">What the list shows.</param>
/// <param name="Description">The description.</param>
/// <param name="CostNote">Information about costs, or null.</param>
/// <param name="HasMeetingPlace">Whether the host named a meeting place.</param>
/// <param name="MeetingPlace">
/// The meeting place. Null when there is none, or when only members see it and the caller is none of them.
/// </param>
/// <param name="PlaceId">
/// The page of the place, when the host chose one from the list and the caller sees the meeting place. Null when it is not
/// listed any more.
/// </param>
/// <param name="PlaceShownTo">Who sees the meeting place: members or everyone.</param>
/// <param name="ConversationId">The group chat, for the host and accepted members, otherwise null.</param>
/// <param name="Saved">Whether the caller saved it.</param>
/// <param name="Waiting">For the host while it is open, how many people wait for an answer. Null otherwise.</param>
public sealed record ActivityResponse(ActivityCardResponse Card, string Description, string? CostNote,
    bool HasMeetingPlace, string? MeetingPlace, Guid? PlaceId, string PlaceShownTo, Guid? ConversationId, bool Saved,
    int? Waiting)
{
    /// <summary>Maps the application's activity to the contract.</summary>
    internal static ActivityResponse From(ActivityDetails activity) => new(ActivityCardResponse.From(activity.Card),
        activity.Description, activity.CostNote, activity.HasPlace, activity.MeetingPlace, activity.PlaceId,
        activity.PlaceShownTo, activity.ConversationId, activity.IsSaved, activity.Waiting);
}
