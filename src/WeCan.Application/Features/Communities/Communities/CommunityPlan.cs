using WeCan.Domain.Features.Communities;

namespace WeCan.Application.Features.Communities.Communities;

/// <summary>What an owner or admin entered, as the app sent it.</summary>
/// <param name="Name">The name.</param>
/// <param name="Description">What it is about.</param>
/// <param name="Rules">How its members treat each other.</param>
/// <param name="Category">The code of a category.</param>
/// <param name="Scope">Whom it is for.</param>
/// <param name="AreaCode">The code of a city or municipality, or null.</param>
/// <param name="Visibility">Who finds it.</param>
/// <param name="Joining">How people become members.</param>
public sealed record CommunityCommand(string? Name, string? Description, string? Rules, string? Category,
    string? Scope, string? AreaCode, string? Visibility, string? Joining);

/// <summary>What an owner or admin entered, after every check that needs no stored data.</summary>
/// <param name="Name">The cleaned name, on one line.</param>
/// <param name="Description">The cleaned description.</param>
/// <param name="Rules">The cleaned rules.</param>
/// <param name="CategoryCode">Has the form of a code. The database knows whether it exists.</param>
/// <param name="Scope">Whom it is for.</param>
/// <param name="AreaCode">Has the form of a code, and fits the scope.</param>
/// <param name="Visibility">Who finds it.</param>
/// <param name="Joining">How people become members.</param>
public sealed record CommunityPlan(string Name, string Description, string Rules, string CategoryCode,
    CommunityScope Scope, string? AreaCode, CommunityVisibility Visibility, CommunityJoining Joining);
