namespace WeCan.Api.Features.Communities.UpdateCommunity;

/// <summary>What became of the change.</summary>
/// <param name="Status">draft or active.</param>
/// <param name="ChangeWaits">
/// Whether a part of it waits for staff. Others see the approved version until then, and GET shows the new one as change.
/// </param>
public sealed record UpdateCommunityResponse(string Status, bool ChangeWaits);
