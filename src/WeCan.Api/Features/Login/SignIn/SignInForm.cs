using Microsoft.AspNetCore.Mvc;

namespace WeCan.Api.Features.Login.SignIn;

/// <summary>
/// The fields a person fills in on the sign-in page. The authorization request's own parameters travel beside them
/// as hidden fields and are read and validated by the token server, not bound here.
/// </summary>
public sealed class SignInForm
{
    /// <summary>The account's verified email address.</summary>
    [FromForm(Name = "email")]
    public string? Email { get; init; }

    /// <summary>The account password. Never logged, stored or written back into the page.</summary>
    [FromForm(Name = "password")]
    public string? Password { get; init; }
}
