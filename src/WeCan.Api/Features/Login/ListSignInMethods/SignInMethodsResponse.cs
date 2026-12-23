namespace WeCan.Api.Features.Login.ListSignInMethods;

/// <summary>The ways the caller's account can sign in. Holds no provider identifier or address.</summary>
/// <param name="Password">Whether the account has a password.</param>
/// <param name="Providers">The linked providers, <c>google</c> then <c>apple</c>.</param>
public sealed record SignInMethodsResponse(bool Password, IReadOnlyList<string> Providers);
