namespace WeCan.Application.Features.Places.RefreshPlaces;

/// <summary>The refreshes of the places. One runs at a time, whichever server starts it.</summary>
public interface IPlaceRefreshes
{
    /// <summary>Starts a refresh when one is due. Returns null when it is not, or when another one runs.</summary>
    /// <param name="every">The age of the last good refresh at which the next one is due.</param>
    /// <param name="again">The pause after an attempt that did not end well.</param>
    /// <param name="now">The current time.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    Task<Guid?> BeginAsync(TimeSpan every, TimeSpan again, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Applies one complete reading, all of it or nothing. The corrections of the team stay. A reading that lacks far too
    /// many of the known places is refused.
    /// </summary>
    Task<PlaceRefresh> ApplyAsync(Guid refreshId, IReadOnlyList<SourcePlace> places, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>Notes that the source could not be read. The places stay as they were.</summary>
    Task FailAsync(Guid refreshId, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>What a refresh did.</summary>
/// <param name="IsRefused">Whether far too many places were missing, so that nothing changed.</param>
/// <param name="Added">New places.</param>
/// <param name="Changed">Places whose source says something else.</param>
/// <param name="Missing">Places the source lost.</param>
public sealed record PlaceRefresh(bool IsRefused, int Added, int Changed, int Missing);
