using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.People;

namespace WeCan.Application.Features.People;

/// <summary>The one limit on opening profiles, shared by every way that leads to one.</summary>
internal static class ProfileViews
{
    /// <summary>Guesses count as well, so the limit does not tell who exists.</summary>
    public static readonly SharedLimit Limit =
        new("people-profiles", PeopleRules.ProfilesPerWindow, PeopleRules.ProfileWindow);
}
