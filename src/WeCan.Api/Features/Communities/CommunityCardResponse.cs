using WeCan.Api.Features.Media;
using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Communities.Communities;

namespace WeCan.Api.Features.Communities;

/// <summary>What a list shows about a community.</summary>
/// <param name="CommunityId">Its identifier.</param>
/// <param name="Name">Its name.</param>
/// <param name="Category">What it is about.</param>
/// <param name="Scope">local, regional or global.</param>
/// <param name="Area">The city or municipality, or null when it names none.</param>
/// <param name="Visibility">public, private or invite_only.</param>
/// <param name="Joining">open, or approval when an admin accepts each person.</param>
/// <param name="Status">draft, waiting_for_check, active, read_only or closed.</param>
/// <param name="Members">How many members it has, with the owner.</param>
/// <param name="Mine">
/// How the caller stands to it: accepted, pending, invited, declined, left or removed. Null when they never had to do with
/// it.
/// </param>
/// <param name="Role">The caller's role: member, moderator, admin or owner. Null while they are no member.</param>
/// <param name="OpenedAt">When staff opened it, in UTC, or null before that.</param>
/// <param name="NewPosts">How many posts of others the caller has not seen, at most 100. Null while they are no member.</param>
/// <param name="Cover">Where to open the cover, or null without one that staff approved.</param>
public sealed record CommunityCardResponse(Guid CommunityId, string Name, ChoiceResponse Category, string Scope,
    AreaResponse? Area, string Visibility, string Joining, string Status, int Members, string? Mine, string? Role,
    DateTimeOffset? OpenedAt, int? NewPosts, PhotoLinksResponse? Cover)
{
    /// <summary>Maps the application's card to the contract.</summary>
    internal static CommunityCardResponse From(CommunityCard card) => new(card.Id, card.Name,
        new ChoiceResponse(card.Category.Code, card.Category.Name, card.Category.NameNe), card.ScopeCode,
        card.Area is { } area ? AreaResponse.From(area) : null, card.VisibilityCode, card.JoiningCode, card.StateCode,
        card.Members, card.MineCode, card.RoleCode, card.OpenedAt, card.NewPosts,
        card.Cover is { } cover ? PhotoLinksResponse.From(cover) : null);
}
