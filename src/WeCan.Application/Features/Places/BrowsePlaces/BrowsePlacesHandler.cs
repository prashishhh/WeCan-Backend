using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Places.Places;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Places.BrowsePlaces;

/// <summary>Lists the places of an area, by name.</summary>
public sealed class BrowsePlacesHandler(FeatureGate gate, IPlaces places)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">The filter and the page, as the app sent them.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<Page<PlaceCard>>> HandleAsync(BrowsePlacesCommand command,
        CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Places, cancellationToken);
        ArgumentNullException.ThrowIfNull(command);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<Page<PlaceCard>>.Refused(refusal);
        }

        return PlaceFilter.TryCreate(command.Categories, command.AreaCode, command.Text) is { } filter
            && PageRequest.TryCreate(command.Cursor, command.Limit) is { } page
                ? await places.BrowseAsync(entry.UserId, filter, page, cancellationToken)
                : new Outcome<Page<PlaceCard>>.Refused(new Refusal.Invalid());
    }
}
