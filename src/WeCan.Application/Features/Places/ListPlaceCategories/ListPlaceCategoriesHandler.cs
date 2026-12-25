using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Places.Places;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Application.Features.Places.ListPlaceCategories;

/// <summary>Lists the kinds of places, for the filter of the app.</summary>
public sealed class ListPlaceCategoriesHandler(FeatureGate gate, IPlaces places)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<IReadOnlyList<Choice>>> HandleAsync(CancellationToken cancellationToken)
    {
        var entry = await gate.EnterAsync(DiscoveryFeature.Places, cancellationToken);
        return entry.Refusal is { } refusal
            ? new Outcome<IReadOnlyList<Choice>>.Refused(refusal)
            : await places.CategoriesAsync(entry.UserId, cancellationToken);
    }
}
