namespace WeCan.Api.Features.Users.ChangeDisplayName;

/// <summary>The saved display name.</summary>
/// <param name="DisplayName">The display name as stored, trimmed.</param>
/// <param name="NextChangeAt">When the display name may change again, or null when it may change now.</param>
public sealed record ChangeDisplayNameResponse(string DisplayName, DateTimeOffset? NextChangeAt);
