namespace WeCan.Api.Features.Places;

/// <summary>The credit that the licence of OpenStreetMap asks for wherever its data is shown (decision 0008).</summary>
/// <param name="Text">The text to show.</param>
/// <param name="Url">The page about the licence, which the text links to.</param>
public sealed record PlaceCreditResponse(string Text, string Url)
{
    /// <summary>The credit of OpenStreetMap.</summary>
    internal static PlaceCreditResponse OpenStreetMap { get; } =
        new("© OpenStreetMap contributors", "https://www.openstreetmap.org/copyright");
}
