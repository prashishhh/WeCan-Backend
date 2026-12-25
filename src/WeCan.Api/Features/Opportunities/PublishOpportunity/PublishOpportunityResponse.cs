namespace WeCan.Api.Features.Opportunities.PublishOpportunity;

/// <summary>What became of the draft.</summary>
/// <param name="Status">waiting_for_check while staff look at it, or published when they approved it already.</param>
public sealed record PublishOpportunityResponse(string Status);
