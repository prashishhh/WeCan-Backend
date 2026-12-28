using WeCan.Api.Features.Media;
using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Communities.Communities;

namespace WeCan.Api.Features.Communities.GetCommunity;

/// <summary>A community as the caller may see it.</summary>
/// <param name="Card">What the list shows.</param>
/// <param name="Description">What it is about.</param>
/// <param name="Rules">How members treat each other.</param>
/// <param name="Owner">Who owns it, or null while it has no owner.</param>
/// <param name="Refusal">Why staff refused it or its last change, for its owner and admins until they send another, otherwise null.</param>
/// <param name="WaitingRequests">How many people wait for an answer, for its owner and admins, otherwise null.</param>
/// <param name="ClosesAt">When a read-only community closes unless WeCan names an owner, in UTC, or null.</param>
/// <param name="Change">A change that waits for staff, for its owner and admins, otherwise null.</param>
/// <param name="NewCover">A cover that waits for staff or was refused, for its owner and admins, otherwise null.</param>
/// <param name="Saved">Whether the caller saved it.</param>
public sealed record CommunityResponse(CommunityCardResponse Card, string Description, string Rules,
    GroupPersonResponse? Owner, string? Refusal, int? WaitingRequests, DateTimeOffset? ClosesAt,
    CommunityChangeResponse? Change, NewCoverResponse? NewCover, bool Saved)
{
    /// <summary>Maps the application's community to the contract.</summary>
    internal static CommunityResponse From(CommunityDetails community) => new(
        CommunityCardResponse.From(community.Card), community.Description, community.Rules,
        community.Owner is { } owner ? GroupPersonResponse.From(owner) : null, community.Refusal, community.Waiting,
        community.ClosesAt, CommunityChangeResponse.From(community.Change),
        NewCoverResponse.From(community.NewCover), community.IsSaved);
}
