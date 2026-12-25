namespace WeCan.Domain.Features.Events;

/// <summary>The stable codes of events in the contract.</summary>
public static class EventCodes
{
    /// <summary>Finds the visibility that a code stands for, or null.</summary>
    public static EventVisibility? ParseVisibility(string? code) => code switch
    {
        "public" => EventVisibility.Public,
        "community" => EventVisibility.Community,
        _ => null
    };

    /// <summary>The stable code of a visibility.</summary>
    public static string Code(EventVisibility visibility) => visibility switch
    {
        EventVisibility.Public => "public",
        EventVisibility.Community => "community",
        _ => throw new ArgumentOutOfRangeException(nameof(visibility), visibility, "Unknown visibility.")
    };

    /// <summary>The stable code of an event's state.</summary>
    public static string Code(EventState state) => state switch
    {
        EventState.Draft => "draft",
        EventState.Waiting => "waiting_for_check",
        EventState.Published => "published",
        EventState.Completed => "completed",
        EventState.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown event state.")
    };
}
