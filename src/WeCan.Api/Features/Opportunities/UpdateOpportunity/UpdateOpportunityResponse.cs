namespace WeCan.Api.Features.Opportunities.UpdateOpportunity;

/// <summary>Where the listing stands after the change.</summary>
/// <param name="Status">draft, published, or waiting_for_check when staff look at a changed text first.</param>
public sealed record UpdateOpportunityResponse(string Status);
