using WeCan.Domain.Features.Now;
using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Now.Sessions;

/// <summary>The checked choices of a person who starts a session.</summary>
/// <param name="Minutes">One of <see cref="NowRules.Lengths"/>.</param>
/// <param name="Intents">What they look for, at least one.</param>
/// <param name="CategoryCode">What they want to do, or null.</param>
/// <param name="Note">Their words, or null.</param>
/// <param name="AreaCode">The city or municipality, or null for the one of their profile.</param>
/// <param name="Audience">Who sees it.</param>
public sealed record NowPlan(int Minutes, IReadOnlyList<Intent> Intents, string? CategoryCode, NowNote? Note,
    string? AreaCode, NowAudience Audience);
