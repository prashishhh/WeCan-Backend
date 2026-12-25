using WeCan.Application.Features.Moderation.Places;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Moderation.ListStaffPlaces;

/// <summary>The outcome of listing places for the team. Contains no HTTP types.</summary>
public abstract record ListStaffPlacesResult
{
    private ListStaffPlacesResult() { }

    /// <summary>One page, by name.</summary>
    public sealed record Found(Page<StaffPlaceCard> Page) : ListStaffPlacesResult;

    /// <summary>A part of the filter or the page is wrong.</summary>
    public sealed record Invalid : ListStaffPlacesResult;

    /// <summary>The caller is not on the team.</summary>
    public sealed record Forbidden : ListStaffPlacesResult;
}
