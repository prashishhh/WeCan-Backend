using WeCan.Application.Features.Media.Covers;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Domain.Features.Communities;

namespace WeCan.Application.Features.Communities.Communities;

/// <summary>What a list shows about a community.</summary>
/// <param name="Id">The community.</param>
/// <param name="Name">Its name.</param>
/// <param name="Category">What it is about.</param>
/// <param name="Scope">Whom it is for.</param>
/// <param name="Area">The city or municipality, or null when it names none.</param>
/// <param name="Visibility">Who finds it.</param>
/// <param name="Joining">How people become members.</param>
/// <param name="State">Its state.</param>
/// <param name="Members">How many members it has, with the owner.</param>
/// <param name="Mine">How the viewer stands to it, or null when they never had to do with it.</param>
/// <param name="Role">The viewer's role, or null while they are no member.</param>
/// <param name="OpenedAt">When staff opened it, or null before that.</param>
/// <param name="NewPosts">How many posts of others a member has not seen, at most 100. Null for everyone else.</param>
/// <param name="Cover">Where to open the approved cover, or null without one.</param>
public sealed record CommunityCard(Guid Id, string Name, Choice Category, CommunityScope Scope, AreaChoice? Area,
    CommunityVisibility Visibility, CommunityJoining Joining, CommunityState State, int Members,
    CommunityMemberState? Mine, CommunityRole? Role, DateTimeOffset? OpenedAt,
    int? NewPosts, PhotoLinks? Cover)
{
    /// <summary>The stable code of the scope.</summary>
    public string ScopeCode => CommunityCodes.Code(Scope);

    /// <summary>The stable code of the visibility.</summary>
    public string VisibilityCode => CommunityCodes.Code(Visibility);

    /// <summary>The stable code of the way of joining.</summary>
    public string JoiningCode => CommunityCodes.Code(Joining);

    /// <summary>The stable code of the state.</summary>
    public string StateCode => CommunityCodes.Code(State);

    /// <summary>The viewer's relation as a stable code, or null.</summary>
    public string? MineCode => Mine is { } mine ? CommunityCodes.Code(mine) : null;

    /// <summary>The stable code of the viewer's role, or null.</summary>
    public string? RoleCode => Role is { } role ? CommunityCodes.Code(role) : null;
}

/// <summary>A community as one viewer may see it.</summary>
/// <param name="Card">What a list shows.</param>
/// <param name="Description">What it is about.</param>
/// <param name="Rules">How its members treat each other.</param>
/// <param name="Owner">Who owns it, or null while it has no owner.</param>
/// <param name="Refusal">Why staff refused it or its last change, for the owner and admins until they send another.</param>
/// <param name="Waiting">How many people wait for an answer, for those who answer, otherwise null.</param>
/// <param name="ClosesAt">When it closes unless staff name an owner, or null.</param>
/// <param name="Change">A change that waits for staff, for the owner and admins, otherwise null.</param>
/// <param name="NewCover">A cover that waits or was refused, for the owner and admins, otherwise null.</param>
public sealed record CommunityDetails(CommunityCard Card, string Description, string Rules, GroupPerson? Owner,
    string? Refusal, int? Waiting, DateTimeOffset? ClosesAt, CommunityChange? Change, NewCover? NewCover)
{
    /// <summary>Whether the viewer saved it. Only the viewer is told.</summary>
    public bool IsSaved { get; init; }
}
