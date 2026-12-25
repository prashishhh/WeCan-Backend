using WeCan.Domain.Features.Communities;

namespace WeCan.Application.Features.Communities.Communities;

/// <summary>A change of an active community that waits for staff, for its owner and admins.</summary>
/// <param name="Name">The new name.</param>
/// <param name="Description">The new description.</param>
/// <param name="Rules">The new rules.</param>
/// <param name="Category">The code of the new category.</param>
/// <param name="Scope">Whom it is for.</param>
/// <param name="AreaCode">Its city or municipality, or null.</param>
/// <param name="Visibility">Who finds it.</param>
/// <param name="SentAt">Since when it waits.</param>
public sealed record CommunityChange(string Name, string Description, string Rules, string Category,
    CommunityScope Scope, string? AreaCode, CommunityVisibility Visibility, DateTimeOffset SentAt)
{
    /// <summary>The stable code of the scope.</summary>
    public string ScopeCode => CommunityCodes.Code(Scope);

    /// <summary>The stable code of the visibility.</summary>
    public string VisibilityCode => CommunityCodes.Code(Visibility);
}
