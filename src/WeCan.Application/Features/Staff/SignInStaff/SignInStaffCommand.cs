namespace WeCan.Application.Features.Staff.SignInStaff;

/// <summary>One sign-in to the dashboard.</summary>
/// <param name="Email">The staff email address.</param>
/// <param name="Password">The password, never logged.</param>
/// <param name="Code">The current code of the authenticator app.</param>
/// <param name="ClientAddress">The network address, for the attempt limit.</param>
public sealed record SignInStaffCommand(string? Email, string? Password, string? Code, string ClientAddress);
