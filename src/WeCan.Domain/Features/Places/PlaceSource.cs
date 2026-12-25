namespace WeCan.Domain.Features.Places;

/// <summary>Where an entry comes from. Values match <c>places.source</c> and are never renumbered.</summary>
public enum PlaceSource
{
    /// <summary>OpenStreetMap, with the corrections of the team on top.</summary>
    OpenStreetMap = 1,

    /// <summary>The team added it.</summary>
    Team = 2
}
