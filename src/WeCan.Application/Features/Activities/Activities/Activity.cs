using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Domain.Features.Activities;

namespace WeCan.Application.Features.Activities.Activities;

/// <summary>What a list shows about an activity.</summary>
/// <param name="Id">The activity.</param>
/// <param name="Title">Its title.</param>
/// <param name="Category">What people do.</param>
/// <param name="Area">The city or municipality.</param>
/// <param name="StartsAt">The start, in UTC.</param>
/// <param name="EndsAt">The end, in UTC.</param>
/// <param name="TimeZone">The time zone it is shown in.</param>
/// <param name="Host">Who hosts it.</param>
/// <param name="Capacity">The size of the group with the host.</param>
/// <param name="Going">How many seats are taken, with the host.</param>
/// <param name="Joining">How people get a seat.</param>
/// <param name="Visibility">Who can find it.</param>
/// <param name="State">Its stored state. Whether it is full or in progress follows from the numbers and the time.</param>
/// <param name="Mine">How the viewer stands to it, or null when they never had to do with it.</param>
/// <param name="IsHost">Whether the viewer hosts it.</param>
/// <param name="Community">The community it belongs to, when the viewer sees that one, or null.</param>
public sealed record ActivityCard(Guid Id, string Title, Choice Category, AreaChoice Area, DateTimeOffset StartsAt,
    DateTimeOffset EndsAt, string TimeZone, GroupPerson Host, int Capacity, int Going, ActivityJoining Joining,
    ActivityVisibility Visibility, ActivityState State, ActivityMemberState? Mine, bool IsHost,
    PlanCommunity? Community)
{
    /// <summary>
    /// Whether joining would give the viewer a seat or a new request now. The viewer's own setup is not part of it.
    /// </summary>
    public bool CanJoin { get; init; }

    /// <summary>The stable code of the way of joining.</summary>
    public string JoiningCode => ActivityCodes.Code(Joining);

    /// <summary>The stable code of the visibility.</summary>
    public string VisibilityCode => ActivityCodes.Code(Visibility);

    /// <summary>The stable code of the state.</summary>
    public string StateCode => ActivityCodes.Code(State);

    /// <summary>The viewer's relation as a stable code: host, or the code of their member state, or null.</summary>
    public string? MineCode => IsHost ? "host" : Mine is { } mine ? ActivityCodes.Code(mine) : null;
}

/// <summary>An activity as one viewer may see it.</summary>
/// <param name="Card">What a list shows.</param>
/// <param name="Description">The description.</param>
/// <param name="CostNote">A note about costs, or null.</param>
/// <param name="HasPlace">Whether the host named a meeting place.</param>
/// <param name="MeetingPlace">The meeting place, or null when there is none or the viewer may not see it.</param>
/// <param name="PlaceId">The listed place it names, or null when there is none or the viewer may not see it.</param>
/// <param name="PlaceForEveryone">Whether everyone sees the meeting place.</param>
/// <param name="ConversationId">The group chat, for the host and accepted members, otherwise null.</param>
public sealed record ActivityDetails(ActivityCard Card, string Description, string? CostNote, bool HasPlace,
    string? MeetingPlace, Guid? PlaceId, bool PlaceForEveryone, Guid? ConversationId)
{
    /// <summary>Whether the viewer saved it. Only the viewer is told.</summary>
    public bool IsSaved { get; init; }

    /// <summary>How many people wait for the host's answer. Null for everyone else, and before and after it is open.</summary>
    public int? Waiting { get; init; }

    /// <summary>The stable code of who sees the meeting place.</summary>
    public string PlaceShownTo =>
        PlaceForEveryone ? ActivityCodes.PlaceForEveryone : ActivityCodes.PlaceForMembers;
}
