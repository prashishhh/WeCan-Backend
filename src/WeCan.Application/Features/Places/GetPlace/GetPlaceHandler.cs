using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Places.Places;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Places.GetPlace;

/// <summary>Reads one listed place.</summary>
public sealed class GetPlaceHandler(FeatureGate gate, IPlaces places)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="placeId">The place.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<PlaceDetails>> HandleAsync(Guid placeId, CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Places, cancellationToken);
        return entry.Refusal is { } refusal
            ? new Outcome<PlaceDetails>.Refused(refusal)
            : await places.GetAsync(entry.UserId, placeId, cancellationToken);
    }
}
