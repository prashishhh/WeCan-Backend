namespace WeCan.Api.Features.Opportunities.UpdateOpportunity;

/// <summary>What became of the change.</summary>
/// <param name="Status">draft or published.</param>
/// <param name="ChangeWaits">
/// Whether a part of it waits for staff. Others see the approved version until then, and GET shows the new one as change.
/// </param>
public sealed record UpdateOpportunityResponse(string Status, bool ChangeWaits);
