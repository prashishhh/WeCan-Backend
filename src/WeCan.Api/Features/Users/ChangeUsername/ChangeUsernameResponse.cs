namespace WeCan.Api.Features.Users.ChangeUsername;

/// <summary>The saved username.</summary>
/// <param name="Username">The username as stored, in lowercase.</param>
/// <param name="NextChangeAt">When the username may change again, or null when it may change now.</param>
public sealed record ChangeUsernameResponse(string Username, DateTimeOffset? NextChangeAt);
