using WeCan.Application.Features.Media.Covers;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Domain.Features.Events;

namespace WeCan.Application.Features.Events.Events;

/// <summary>What a list shows about an event.</summary>
/// <param name="Id">The event.</param>
/// <param name="Title">Its title.</param>
/// <param name="Category">What it is about.</param>
/// <param name="Area">The city or municipality.</param>
/// <param name="StartsAt">The start, in UTC.</param>
/// <param name="EndsAt">The end, in UTC.</param>
/// <param name="TimeZone">The time zone it is shown in.</param>
/// <param name="Organizer">Who organizes it.</param>
/// <param name="IsOnline">Whether people can take part through a link.</param>
/// <param name="Capacity">How many people can register.</param>
/// <param name="Registered">How many did.</param>
/// <param name="RegistrationEndsAt">Until when people register, in UTC.</param>
/// <param name="Visibility">Who can find it.</param>
/// <param name="State">Its stored state. Whether it is full or in progress follows from the numbers and the time.</param>
/// <param name="IsRegistered">Whether the viewer has a seat.</param>
/// <param name="IsOrganizer">Whether the viewer organizes it.</param>
/// <param name="Community">The community it belongs to, when the viewer sees that one, or null.</param>
/// <param name="Cover">Where to open the approved cover, or null without one.</param>
public sealed record EventCard(Guid Id, string Title, Choice Category, AreaChoice Area, DateTimeOffset StartsAt,
    DateTimeOffset EndsAt, string TimeZone, GroupPerson Organizer, bool IsOnline, int Capacity, int Registered,
    DateTimeOffset RegistrationEndsAt, EventVisibility Visibility, EventState State, bool IsRegistered,
    bool IsOrganizer, PlanCommunity? Community, PhotoLinks? Cover)
{
    /// <summary>Whether registering would give the viewer a seat now. The viewer's own setup is not part of it.</summary>
    public bool CanRegister { get; init; }

    /// <summary>The stable code of the visibility.</summary>
    public string VisibilityCode => EventCodes.Code(Visibility);

    /// <summary>The stable code of the state.</summary>
    public string StateCode => EventCodes.Code(State);

    /// <summary>The viewer's part in it as a stable code: organizer or registered, or null.</summary>
    public string? MineCode => IsOrganizer ? "organizer" : IsRegistered ? "registered" : null;
}

/// <summary>An event as one viewer may see it.</summary>
/// <param name="Card">What a list shows.</param>
/// <param name="Description">The description.</param>
/// <param name="Venue">Where it takes place, or null for one that is only online.</param>
/// <param name="PlaceId">The listed place it names, or null.</param>
/// <param name="OnlineLink">The link, for the organizer and registered people only, otherwise null.</param>
/// <param name="Refusal">What staff wrote when they refused it or its last change, for the organizer only, otherwise null.</param>
/// <param name="Change">A change that waits for staff, for the organizer only, otherwise null.</param>
/// <param name="NewCover">A cover that waits or was refused, for the organizer only, otherwise null.</param>
public sealed record EventDetails(EventCard Card, string Description, string? Venue, Guid? PlaceId,
    string? OnlineLink, string? Refusal, EventChange? Change, NewCover? NewCover)
{
    /// <summary>Whether the viewer saved it. Only the viewer is told.</summary>
    public bool IsSaved { get; init; }
}
