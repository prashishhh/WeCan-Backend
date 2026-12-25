using WeCan.Domain.Features.Activities;
using WeCan.Domain.Features.Plans;

namespace WeCan.Application.Features.Activities.Activities;

/// <summary>What a host entered, as the app sent it.</summary>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Category">The code of a category.</param>
/// <param name="AreaCode">The code of a city or municipality.</param>
/// <param name="StartsAt">The start.</param>
/// <param name="EndsAt">The end.</param>
/// <param name="TimeZone">The name of the time zone.</param>
/// <param name="MeetingPlace">The meeting place, or null.</param>
/// <param name="PlaceId">The place chosen from the list, or null.</param>
/// <param name="PlaceShownTo">Who sees the meeting place, or null for the members.</param>
/// <param name="Capacity">The size of the group with the host.</param>
/// <param name="Joining">How people get a seat.</param>
/// <param name="Visibility">Who can find it.</param>
/// <param name="CommunityId">The community it belongs to, or null.</param>
/// <param name="CostNote">A note about costs, or null.</param>
public sealed record ActivityCommand(string? Title, string? Description, string? Category, string? AreaCode,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? TimeZone, string? MeetingPlace, Guid? PlaceId, string? PlaceShownTo,
    int Capacity, string? Joining, string? Visibility, Guid? CommunityId, string? CostNote);

/// <summary>What a host entered, after every check that needs no stored data.</summary>
/// <param name="Title">The cleaned title, on one line.</param>
/// <param name="Description">The cleaned description.</param>
/// <param name="CategoryCode">Has the form of a code. The database knows whether it exists.</param>
/// <param name="AreaCode">The same.</param>
/// <param name="Time">When it takes place.</param>
/// <param name="MeetingPlace">The meeting place, or null.</param>
/// <param name="PlaceId">The place chosen from the list, or null. The database knows whether it is listed, and names it when the text is empty.</param>
/// <param name="PlaceForEveryone">Whether everyone sees the meeting place (decision C16).</param>
/// <param name="Capacity">The size of the group with the host.</param>
/// <param name="Joining">How people get a seat.</param>
/// <param name="Visibility">Who can find it.</param>
/// <param name="CommunityId">The community it belongs to, or null. The database knows whether the host is in it.</param>
/// <param name="CostNote">A note about costs, or null. The app takes no money.</param>
public sealed record ActivityPlan(string Title, string Description, string CategoryCode, string AreaCode, PlanTime Time,
    string? MeetingPlace, Guid? PlaceId, bool PlaceForEveryone, int Capacity, ActivityJoining Joining, ActivityVisibility Visibility,
    Guid? CommunityId, string? CostNote);
