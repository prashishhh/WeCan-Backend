namespace WeCan.Api.Features.Users.GetAccountNames;

/// <summary>The caller's public names and when each may next change.</summary>
/// <param name="DisplayName">The public display name.</param>
/// <param name="Username">The username, in lowercase.</param>
/// <param name="DisplayNameChangeableAt">When the display name may next change, or null when it may change now.</param>
/// <param name="UsernameChangeableAt">When the username may next change, or null when it may change now.</param>
public sealed record AccountNamesResponse(string DisplayName, string Username, DateTimeOffset? DisplayNameChangeableAt,
    DateTimeOffset? UsernameChangeableAt);
