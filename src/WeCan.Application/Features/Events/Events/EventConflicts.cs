namespace WeCan.Application.Features.Events.Events;

/// <summary>The stable codes of what the state of an event does not allow.</summary>
public static class EventConflicts
{
    /// <summary>Every seat is taken.</summary>
    public const string Full = "event_full";

    /// <summary>Registration has ended, or the organizer removed the person.</summary>
    public const string RegistrationClosed = "registration_closed";

    /// <summary>It has started, so nothing about it changes.</summary>
    public const string AlreadyStarted = "already_started";

    /// <summary>It is over or cancelled.</summary>
    public const string Closed = "event_closed";

    /// <summary>It is still a draft.</summary>
    public const string NotPublished = "not_published";

    /// <summary>Staff look at it, so nothing in it changes.</summary>
    public const string WaitingForCheck = "waiting_for_check";

    /// <summary>The number of seats cannot be smaller than the number of registered people.</summary>
    public const string CapacityBelowRegistered = "capacity_below_registered";

    /// <summary>The organizer is there anyway and takes no seat.</summary>
    public const string OwnEvent = "own_event";

    /// <summary>The organizer is not in the community that the draft names, or that one is not active.</summary>
    public const string NotInCommunity = "not_in_community";

    /// <summary>The place that the draft names left the list.</summary>
    public const string PlaceNotListed = "place_not_listed";
}
