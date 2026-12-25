namespace WeCan.Api.Features.Communities.JoinCommunity;

/// <summary>Whether the caller is a member now.</summary>
/// <param name="Status">accepted, or pending while an admin has to answer.</param>
public sealed record JoinCommunityResponse(string Status);
