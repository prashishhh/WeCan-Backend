namespace WeCan.Application.Features.Login.GetSignInPage;

/// <summary>What the sign-in form shows before anything is submitted.</summary>
/// <param name="Login">An email address or phone number to fill in, or null to leave the field empty.</param>
public sealed record SignInPage(string? Login);
