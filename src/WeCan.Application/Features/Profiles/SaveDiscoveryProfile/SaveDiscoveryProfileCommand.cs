namespace WeCan.Application.Features.Profiles.SaveDiscoveryProfile;

/// <summary>Unchecked answers, as the app sent them. They replace every stored answer.</summary>
public sealed record SaveDiscoveryProfileCommand(IReadOnlyList<string?>? Intents, IReadOnlyList<string?>? Interests,
    string? AreaCode, string? Bio, IReadOnlyList<string?>? Languages, bool ShowAge);
