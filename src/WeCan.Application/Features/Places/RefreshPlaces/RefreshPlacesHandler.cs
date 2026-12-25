using WeCan.Application.Features.Safety.PublicText;
using WeCan.Domain.Features.Places;

namespace WeCan.Application.Features.Places.RefreshPlaces;

/// <summary>Reads the source of the places again when that is due.</summary>
/// <remarks>
/// The whole source is read before anything changes, so an outage or a broken file leaves the stored places as they are.
/// Anybody can edit OpenStreetMap, so an entry with a banned word is passed over (decision C23).
/// </remarks>
public sealed class RefreshPlacesHandler(IPlaceRefreshes refreshes, IPlaceSource source, IPublicTextFilter filter,
    TimeProvider clock)
{
    /// <summary>Runs one refresh. Returns null when none is due.</summary>
    /// <param name="cancellationToken">Cancels the refresh before it changes anything.</param>
    public async Task<PlaceRefresh?> HandleAsync(CancellationToken cancellationToken)
    {
        if (await refreshes.BeginAsync(PlaceRules.RefreshEvery, PlaceRules.RefreshAgain, clock.GetUtcNow(),
                cancellationToken) is not { } refreshId)
        {
            return null;
        }

        try
        {
            var places = new List<SourcePlace>();
            foreach (var place in await source.ReadAsync(cancellationToken))
            {
                if (await filter.AllowsAsync($"{place.Name}\n{place.Address}\n{place.OpeningHours}", cancellationToken))
                {
                    places.Add(place);
                }
            }

            return await refreshes.ApplyAsync(refreshId, places, clock.GetUtcNow(), cancellationToken);
        }
        catch
        {
            // The attempt is over whatever stopped it, also a server that shuts down.
            await refreshes.FailAsync(refreshId, clock.GetUtcNow(), CancellationToken.None);
            throw;
        }
    }
}
