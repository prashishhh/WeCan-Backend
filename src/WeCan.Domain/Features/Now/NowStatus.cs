namespace WeCan.Domain.Features.Now;

/// <summary>The state of a session. Values match <c>now_sessions.status</c> and are never renumbered.</summary>
public enum NowStatus
{
    /// <summary>Others can see it and invite.</summary>
    Active = 1,

    /// <summary>An invitation was accepted, which hides it (decision C15).</summary>
    Matched = 2,

    /// <summary>Hidden for now by its publisher. The end time does not move.</summary>
    Paused = 3,

    /// <summary>Ended by its publisher, or because their profile was hidden or their account closed.</summary>
    Ended = 4,

    /// <summary>Its time is over.</summary>
    Expired = 5
}
