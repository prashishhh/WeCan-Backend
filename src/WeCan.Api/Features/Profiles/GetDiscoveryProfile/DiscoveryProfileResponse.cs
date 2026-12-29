using WeCan.Application.Features.Profiles.DiscoveryProfiles;

namespace WeCan.Api.Features.Profiles.GetDiscoveryProfile;

/// <summary>The caller's own Discovery profile. Only its holder receives this form of it.</summary>
/// <param name="Intents">What the person looks for.</param>
/// <param name="Interests">Codes of the chosen interests.</param>
/// <param name="Area">The city or municipality, or null when none is chosen.</param>
/// <param name="Bio">The public text, or null when none is written.</param>
/// <param name="Languages">Codes of the chosen languages.</param>
/// <param name="ShowAge">Whether others may see the person's age in years.</param>
/// <param name="Age">The person's own age in years, also while others may not see it.</param>
/// <param name="Visible">Whether the person turned visibility on.</param>
/// <param name="Missing">Required fields that are still empty: intents, interests, area, bio or photo.</param>
/// <param name="ConsentDocument">The document to accept before appearing, or null while none is published.</param>
public sealed record DiscoveryProfileResponse(IReadOnlyList<string> Intents, IReadOnlyList<string> Interests,
    AreaResponse? Area, string? Bio, IReadOnlyList<string> Languages, bool ShowAge, int Age,
    bool Visible, IReadOnlyList<string> Missing, DiscoveryConsentDocumentResponse? ConsentDocument)
{
    /// <summary>Maps the application's view to the contract.</summary>
    internal static DiscoveryProfileResponse From(DiscoveryProfileView view) => new(view.Intents, view.Interests,
        view.Area is { } area ? AreaResponse.From(area) : null, view.Bio, view.Languages, view.ShowAge, view.Age,
        view.Visible, view.Missing, view.ConsentDocument is { } document
            ? new DiscoveryConsentDocumentResponse(document.Id, document.Version, document.Url)
            : null);
}
