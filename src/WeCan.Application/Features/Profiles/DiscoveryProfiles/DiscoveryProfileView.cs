using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Profiles.DiscoveryProfiles;

/// <summary>A person's own Discovery profile, as reading and saving return it.</summary>
/// <param name="Intents">Codes of what the person looks for.</param>
/// <param name="Interests">Codes of the chosen interests.</param>
/// <param name="Area">The city or municipality, or null when none is chosen.</param>
/// <param name="Bio">The public text, or null when none is written.</param>
/// <param name="Languages">Codes of the chosen languages.</param>
/// <param name="ShowAge">Whether others may see the person's age in years.</param>
/// <param name="Age">The person's own age in years, also while others may not see it.</param>
/// <param name="Visible">Whether the person turned visibility on.</param>
/// <param name="Missing">Codes of the required fields that are still empty.</param>
/// <param name="ConsentDocument">The document to accept before appearing, or null while none is published.</param>
public sealed record DiscoveryProfileView(IReadOnlyList<string> Intents, IReadOnlyList<string> Interests,
    AreaChoice? Area, string? Bio, IReadOnlyList<string> Languages, bool ShowAge, int Age,
    bool Visible, IReadOnlyList<string> Missing, DiscoveryConsentDocument? ConsentDocument)
{
    /// <summary>Describes a stored profile and what it still needs.</summary>
    internal static DiscoveryProfileView From(DiscoveryProfileState state) => new(
        [.. state.Intents.Select(IntentCodes.Code)], state.Interests, state.Area, state.Bio, state.Languages,
        state.ShowAge, state.Age, state.IsVisible,
        ProfileFieldCodes.Codes(DiscoveryProfileRules.Missing(state.Intents.Count > 0, state.Interests.Count > 0,
            state.Area is not null, state.Bio is not null, state.HasMainPhoto)),
        state.ConsentDocument);
}
