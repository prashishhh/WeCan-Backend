using System.Text.Json.Serialization;

namespace WeCan.Api.Features.Staff.SignInStaff;

/// <summary>A sign-in to the staff dashboard.</summary>
/// <param name="Email">The staff email address.</param>
/// <param name="Password">The password.</param>
/// <param name="Code">The current six-digit code of the authenticator app.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SignInStaffRequest(
    [property: JsonRequired] string Email,
    [property: JsonRequired] string Password,
    [property: JsonRequired] string Code);
