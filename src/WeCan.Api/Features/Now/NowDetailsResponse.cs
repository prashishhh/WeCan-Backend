using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Now.Sessions;

namespace WeCan.Api.Features.Now;

/// <summary>What a session says.</summary>
/// <param name="Intents">What its publisher looks for.</param>
/// <param name="Category">What they want to do, or null.</param>
/// <param name="Note">Their words, or null.</param>
/// <param name="Area">Their city or municipality. It never says where they are.</param>
/// <param name="Audience">Who sees it: nearby or connections.</param>
/// <param name="Minutes">Its length.</param>
/// <param name="StartsAt">When it started, in UTC.</param>
/// <param name="EndsAt">When its time is over, in UTC.</param>
public sealed record NowDetailsResponse(IReadOnlyList<string> Intents, ChoiceResponse? Category, string? Note,
    AreaResponse Area, string Audience, int Minutes, DateTimeOffset StartsAt, DateTimeOffset EndsAt)
{
    /// <summary>Maps the application's session to the contract.</summary>
    internal static NowDetailsResponse From(NowDetails details) => new(details.IntentCodeList,
        details.Category is { } category ? new ChoiceResponse(category.Code, category.Name, category.NameNe) : null,
        details.Note, AreaResponse.From(details.Area), details.AudienceCode, details.Minutes, details.StartsAt,
        details.EndsAt);
}
