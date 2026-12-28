using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Places.Places;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Places.GetPlace;

/// <summary>Reads one listed place.</summary>
public sealed class GetPlaceHandler(FeatureGate gate, IPlaces places, ISavedItems saved)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="placeId">The place.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<PlaceDetails>> HandleAsync(Guid placeId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Places, cancellationToken);
        if (entry.Refusal is { } refusal)
        {
            return new Outcome<PlaceDetails>.Refused(refusal);
        }

        var found = await places.GetAsync(entry.UserId, placeId, cancellationToken);
        return found is Outcome<PlaceDetails>.Done(var details)
            ? new Outcome<PlaceDetails>.Done(details with
            {
                IsSaved = await saved.HasAsync(entry.UserId, SavedItemType.Place, placeId, cancellationToken)
            })
            : found;
    }
}
