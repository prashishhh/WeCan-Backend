using WeCan.Application.Features.Communities.Communities;

namespace WeCan.Api.Features.Communities.GetCommunity;

/// <summary>A change of an active community that waits for staff. An app fills its form with it.</summary>
/// <param name="Name">The new name.</param>
/// <param name="Description">The new description.</param>
/// <param name="Rules">The new rules.</param>
/// <param name="Category">The code of the new category.</param>
/// <param name="Scope">Whom it is for: local, regional or global.</param>
/// <param name="AreaCode">Its city or municipality, or null.</param>
/// <param name="Visibility">Who finds it: public, private or invite_only.</param>
/// <param name="SentAt">Since when it waits, in UTC.</param>
public sealed record CommunityChangeResponse(string Name, string Description, string Rules, string Category,
    string Scope, string? AreaCode, string Visibility, DateTimeOffset SentAt)
{
    /// <summary>Maps the application's change to the contract.</summary>
    internal static CommunityChangeResponse? From(CommunityChange? change) => change is null ? null : new(change.Name,
        change.Description, change.Rules, change.Category, change.ScopeCode, change.AreaCode,
        change.VisibilityCode, change.SentAt);
}
