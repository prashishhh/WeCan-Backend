using WeCan.Application.Features.Moderation.OwnerlessCommunities;

namespace WeCan.Api.Features.Moderation.GetOwnerlessCommunity;

/// <summary>A community that needs an owner.</summary>
/// <param name="CommunityId">Its identifier.</param>
/// <param name="Name">Its name.</param>
/// <param name="Description">What it is about.</param>
/// <param name="Rules">How members treat each other.</param>
/// <param name="FormerOwner">Who owned it.</param>
/// <param name="ReadOnlySince">Since when it has no owner, in UTC.</param>
/// <param name="ClosesAt">When it closes unless somebody is named, in UTC.</param>
/// <param name="Members">How many members it has.</param>
/// <param name="Candidates">
/// At most 50 members with an active account: the higher role first, then the longest-serving.
/// </param>
public sealed record OwnerlessCommunityResponse(Guid CommunityId, string Name, string Description, string Rules,
    ReviewedPersonResponse FormerOwner, DateTimeOffset ReadOnlySince, DateTimeOffset ClosesAt, int Members,
    IReadOnlyList<OwnerCandidateResponse> Candidates)
{
    /// <summary>Maps the application's community to the contract.</summary>
    internal static OwnerlessCommunityResponse From(OwnerlessCommunity community) => new(community.Id, community.Name,
        community.Description, community.Rules, ReviewedPersonResponse.From(community.FormerOwner),
        community.ReadOnlySince, community.ClosesAt, community.Members,
        [.. community.Candidates.Select(item => new OwnerCandidateResponse(ReviewedPersonResponse.From(item.Person),
            item.RoleCode, item.JoinedAt))]);
}

/// <summary>A member who could own the community.</summary>
/// <param name="Person">Who it is.</param>
/// <param name="Role">member or moderator.</param>
/// <param name="JoinedAt">Since when they are a member, in UTC.</param>
public sealed record OwnerCandidateResponse(ReviewedPersonResponse Person, string Role, DateTimeOffset JoinedAt);
