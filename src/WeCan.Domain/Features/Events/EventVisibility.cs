namespace WeCan.Domain.Features.Events;

/// <summary>Who can find an event. Values match <c>events.visibility</c> and are never renumbered.</summary>
public enum EventVisibility
{
    /// <summary>Everyone.</summary>
    Public = 1,

    /// <summary>The members of its community.</summary>
    Community = 2
}
