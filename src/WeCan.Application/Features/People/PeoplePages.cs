using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.People;

namespace WeCan.Application.Features.People;

/// <summary>The one limit on reading pages of people, shared by the list and the cards.</summary>
internal static class PeoplePages
{
    /// <summary>A card tells a name, an age and a photo, so reading very many of them is stopped.</summary>
    public static readonly SharedLimit Limit =
        new("people-pages", PeopleRules.PagesPerWindow, PeopleRules.ProfileWindow);
}
