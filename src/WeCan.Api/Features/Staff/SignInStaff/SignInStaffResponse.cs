namespace WeCan.Api.Features.Staff.SignInStaff;

/// <summary>A new staff session.</summary>
/// <param name="Token">The bearer for staff routes. It is shown once and never works in the app.</param>
/// <param name="ExpiresAt">When the session ends at the latest. It ends earlier after 30 minutes without a request.</param>
public sealed record SignInStaffResponse(string Token, DateTimeOffset ExpiresAt);
