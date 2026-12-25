namespace WeCan.Domain.Features.Activities;

/// <summary>The state of an activity. Values match <c>activities.state</c> and are never renumbered.</summary>
public enum ActivityState
{
    /// <summary>Only its host sees it.</summary>
    Draft = 1,

    /// <summary>Others can see and join it. It stays in this state while it is in progress.</summary>
    Published = 2,

    /// <summary>Its time is over.</summary>
    Completed = 3,

    /// <summary>Called off by its host, with the host's account (decision C25), or by staff.</summary>
    Cancelled = 4
}
