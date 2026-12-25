using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Profiles.SaveDiscoveryProfile;

/// <summary>
/// Every answer of the caller's Discovery profile. All members must be sent, because the request replaces the stored
/// answers; an empty list or null leaves a question unanswered. The account is always the caller's own.
/// </summary>
/// <param name="Intents">
/// Any of friendship, socializing, activities, study, fitness, exploration and professional_networking.
/// </param>
/// <param name="Interests">Up to 10 codes from the interests list.</param>
/// <param name="AreaCode">The code of a city or municipality from the area search.</param>
/// <param name="Bio">20 to 300 characters without phone numbers, email addresses or links.</param>
/// <param name="Languages">Up to 5 codes from the languages list.</param>
/// <param name="ShowAge">Whether others may see the person's age in years.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveDiscoveryProfileRequest(
    [property: JsonRequired] IReadOnlyList<string> Intents,
    [property: JsonRequired] IReadOnlyList<string> Interests,
    [property: JsonRequired] string? AreaCode,
    [property: JsonRequired] string? Bio,
    [property: JsonRequired] IReadOnlyList<string> Languages,
    [property: JsonRequired] bool ShowAge);
