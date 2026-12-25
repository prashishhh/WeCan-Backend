namespace WeCan.Domain.Features.Communities;

/// <summary>The state of a community. Values match <c>communities.state</c> and are never renumbered.</summary>
public enum CommunityState
{
    /// <summary>Only its owner sees it. A refused one comes back here with the reason.</summary>
    Draft = 1,

    /// <summary>It waits for staff (decision C18). Its owner cannot change it meanwhile.</summary>
    Waiting = 2,

    /// <summary>Others can find and join it.</summary>
    Active = 3,

    /// <summary>It has no owner, because their account ended and no admin could take over (decision C26).</summary>
    ReadOnly = 4,

    /// <summary>Closed by its owner, by staff, or after it had no owner for some time.</summary>
    Closed = 5
}
