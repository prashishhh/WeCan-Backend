namespace WeCan.Application.Features.Places.Places;

/// <summary>What the licence or the owner of a photo asks to be shown with it.</summary>
/// <param name="Text">Who made it, and under which licence.</param>
/// <param name="Url">The https page that the text links to.</param>
public sealed record PhotoCredit(string Text, string Url);
