namespace WeCan.Application.Features.Login.SignIn;

/// <summary>A password sign-in attempt from the sign-in page.</summary>
/// <param name="Login">The submitted email address or phone number, as typed.</param>
/// <param name="Password">The submitted password. Never stored, logged or returned.</param>
/// <param name="ClientAddress">The caller's network address, used only as a rate-limit partition.</param>
/// <param name="Device">The app client, its granted scopes and the device kind, for the session.</param>
public sealed record SignInCommand(string? Login, string? Password, string ClientAddress, SignInDevice Device);

/// <summary>What the new session is for, taken from the validated authorization request.</summary>
/// <param name="ClientId">The app client.</param>
/// <param name="Scopes">The scopes the request asked for, already checked by the token server.</param>
/// <param name="Label">A coarse device kind, such as iPhone.</param>
public sealed record SignInDevice(string ClientId, IReadOnlyList<string> Scopes, string Label);
