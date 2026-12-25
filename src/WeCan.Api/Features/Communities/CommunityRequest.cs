using System.Text.Json.Serialization;
using WeCan.Application.Features.Communities.Communities;

namespace WeCan.Api.Features.Communities;

/// <summary>What an owner or admin enters. A change sends every field again.</summary>
/// <param name="Name">Up to 80 characters on one line.</param>
/// <param name="Description">Up to 1,000 characters.</param>
/// <param name="Rules">How members treat each other, up to 2,000 characters.</param>
/// <param name="Category">A code from the list of categories.</param>
/// <param name="Scope">local, regional or global.</param>
/// <param name="Visibility">public, private or invite_only.</param>
/// <param name="Joining">open or approval.</param>
/// <param name="AreaCode">
/// A city or municipality. Required for a local community, possible for a regional one and refused for a global one.
/// </param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CommunityRequest(
    [property: JsonRequired] string Name,
    [property: JsonRequired] string Description,
    [property: JsonRequired] string Rules,
    [property: JsonRequired] string Category,
    [property: JsonRequired] string Scope,
    [property: JsonRequired] string Visibility,
    [property: JsonRequired] string Joining,
    string? AreaCode = null)
{
    /// <summary>Maps the request to the application's command.</summary>
    internal CommunityCommand ToCommand() =>
        new(Name, Description, Rules, Category, Scope, AreaCode, Visibility, Joining);
}
