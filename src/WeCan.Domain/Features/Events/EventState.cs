namespace WeCan.Domain.Features.Events;

/// <summary>Where an event stands. Values match <c>events.state</c> and are never renumbered.</summary>
/// <remarks>Whether it is full or in progress follows from the registrations and the time.</remarks>
public enum EventState
{
    /// <summary>Only its organizer sees it.</summary>
    Draft = 1,

    /// <summary>Staff look at it before others do (decision C17).</summary>
    Waiting = 2,

    /// <summary>Others find it.</summary>
    Published = 3,

    /// <summary>Its end has passed.</summary>
    Completed = 4,

    /// <summary>Called off by its organizer, with their account, or by staff.</summary>
    Cancelled = 5
}
