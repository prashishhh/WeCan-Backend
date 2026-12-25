using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Now.StartNowSession;

/// <summary>What the caller tells others about the time they are free. It starts now.</summary>
/// <param name="Minutes">30, 60, 90 or 120.</param>
/// <param name="Intents">What the caller looks for, at least one of the profile's intent codes.</param>
/// <param name="Audience">
/// nearby, for people in the same city or municipality who share an intent, or connections.
/// </param>
/// <param name="Category">A code from the list of categories, or null.</param>
/// <param name="Note">Optional words, up to 140 characters, without contact details.</param>
/// <param name="AreaCode">A city or municipality, or null for the one of the profile.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StartNowSessionRequest(
    [property: JsonRequired] int Minutes,
    [property: JsonRequired] IReadOnlyList<string> Intents,
    [property: JsonRequired] string Audience,
    string? Category = null,
    string? Note = null,
    string? AreaCode = null);
