namespace WeCan.Api.Features.Users.CheckNewUsername;

/// <summary>Whether a username is free at this moment, without who has it or why it is not free.</summary>
/// <param name="Username">The username as it would be stored, in lowercase.</param>
/// <param name="Available">Whether the caller could take it. Their current username counts as free.</param>
public sealed record CheckNewUsernameResponse(string Username, bool Available);
