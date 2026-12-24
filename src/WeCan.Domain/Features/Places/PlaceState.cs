namespace WeCan.Domain.Features.Places;

/// <summary>What people see of a place. Values match <c>places.state</c> and are never renumbered.</summary>
public enum PlaceState
{
    /// <summary>Added by the team and not shown yet.</summary>
    Draft = 1,

    /// <summary>Shown to everybody.</summary>
    Listed = 2,

    /// <summary>Not shown, because its source does not have it any more.</summary>
    NeedsChecking = 3,

    /// <summary>Not shown, because staff decided so.</summary>
    Hidden = 4
}
