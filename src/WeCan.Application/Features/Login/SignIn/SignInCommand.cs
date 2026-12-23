namespace WeCan.Application.Features.Login.SignIn;

/// <summary>A password sign-in attempt from the sign-in page.</summary>
/// <param name="Email">The submitted email address, as typed.</param>
/// <param name="Password">The submitted password. Never stored, logged or returned.</param>
/// <param name="ClientAddress">The caller's network address, used only as a rate-limit partition.</param>
public sealed record SignInCommand(string? Email, string? Password, string ClientAddress);
