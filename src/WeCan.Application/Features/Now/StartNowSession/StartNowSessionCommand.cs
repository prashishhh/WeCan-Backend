namespace WeCan.Application.Features.Now.StartNowSession;

/// <summary>Unchecked choices, as the app sent them.</summary>
public sealed record StartNowSessionCommand(int Minutes, IReadOnlyList<string?>? Intents, string? Category,
    string? Note, string? AreaCode, string? Audience);
