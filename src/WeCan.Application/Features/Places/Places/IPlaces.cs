using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Places.Places;

/// <summary>The listed places. A place that is a draft, hidden or needs checking does not exist here.</summary>
public interface IPlaces
{
    /// <summary>One page of places, by name.</summary>
    Task<Outcome<Page<PlaceCard>>> BrowseAsync(Guid userId, PlaceFilter filter, PageRequest page,
        CancellationToken cancellationToken);

    /// <summary>One place.</summary>
    Task<Outcome<PlaceDetails>> GetAsync(Guid userId, Guid placeId, CancellationToken cancellationToken);

    /// <summary>The cards of those places that are listed.</summary>
    Task<IReadOnlyList<PlaceCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> placeIds,
        CancellationToken cancellationToken);

    /// <summary>What kinds of places there are, by English name.</summary>
    Task<Outcome<IReadOnlyList<Choice>>> CategoriesAsync(Guid userId, CancellationToken cancellationToken);
}
