namespace WeCan.Api.Features.Plans;

/// <summary>The community that a plan belongs to.</summary>
/// <param name="CommunityId">Its identifier.</param>
/// <param name="Name">Its name.</param>
public sealed record PlanCommunityResponse(Guid CommunityId, string Name);
