using WeCan.Domain.Features.Events;
using WeCan.Domain.Features.Plans;

namespace WeCan.Application.Features.Events.Events;

/// <summary>What an organizer entered, as the app sent it.</summary>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Category">The code of a category.</param>
/// <param name="AreaCode">The code of a city or municipality.</param>
/// <param name="StartsAt">The start.</param>
/// <param name="EndsAt">The end.</param>
/// <param name="TimeZone">The name of the time zone.</param>
/// <param name="Venue">Where it takes place, or null.</param>
/// <param name="PlaceId">The place chosen from the list, or null.</param>
/// <param name="OnlineLink">The address of an online event, or null.</param>
/// <param name="Capacity">How many people can register.</param>
/// <param name="RegistrationEndsAt">Until when they can, or null for the start.</param>
/// <param name="Visibility">Who can find it.</param>
/// <param name="CommunityId">The community it belongs to, or null.</param>
public sealed record EventCommand(string? Title, string? Description, string? Category, string? AreaCode,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? TimeZone, string? Venue, Guid? PlaceId, string? OnlineLink, int Capacity,
    DateTimeOffset? RegistrationEndsAt, string? Visibility, Guid? CommunityId);

/// <summary>What an organizer entered, after every check that needs no stored data.</summary>
/// <param name="Title">The cleaned title, on one line.</param>
/// <param name="Description">The cleaned description.</param>
/// <param name="CategoryCode">Has the form of a code. The database knows whether it exists.</param>
/// <param name="AreaCode">The same.</param>
/// <param name="Time">When it takes place.</param>
/// <param name="Venue">Where it takes place, or null for one that is only online.</param>
/// <param name="PlaceId">The place chosen from the list, or null. The database knows whether it is listed, and names it when the text is empty.</param>
/// <param name="OnlineLink">The checked address, or null.</param>
/// <param name="Capacity">How many people can register.</param>
/// <param name="RegistrationEndsAt">Until when they can, when that is before the start, otherwise null.</param>
/// <param name="Visibility">Who can find it.</param>
/// <param name="CommunityId">The community it belongs to, or null. The database knows whether the organizer is in it.</param>
public sealed record EventPlan(string Title, string Description, string CategoryCode, string AreaCode, PlanTime Time,
    string? Venue, Guid? PlaceId, OnlineLink? OnlineLink, int Capacity, DateTimeOffset? RegistrationEndsAt, EventVisibility Visibility,
    Guid? CommunityId);
