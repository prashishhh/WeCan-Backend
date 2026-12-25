using WeCan.Application.Features.Media.Covers;

namespace WeCan.Api.Features.Media;

/// <summary>A cover that others do not see yet.</summary>
/// <param name="State">waiting while staff look at it, or refused.</param>
/// <param name="Refusal">Why it was refused: unclear, objectionable or contact_details. Null while it waits.</param>
/// <param name="Links">Where to open it.</param>
public sealed record NewCoverResponse(string State, string? Refusal, PhotoLinksResponse Links)
{
    /// <summary>Maps the application's cover to the contract, and none to null.</summary>
    internal static NewCoverResponse? From(NewCover? cover) => cover is null
        ? null : new NewCoverResponse(cover.StateCode, cover.RefusalCode, PhotoLinksResponse.From(cover.Links));
}
