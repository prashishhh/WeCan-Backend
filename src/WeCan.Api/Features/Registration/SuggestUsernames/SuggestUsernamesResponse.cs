namespace WeCan.Api.Features.Registration.SuggestUsernames;

/// <summary>Up to five distinct available candidates, in preference order.</summary>
public sealed record SuggestUsernamesResponse(IReadOnlyList<string> Suggestions);
