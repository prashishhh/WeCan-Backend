using Microsoft.AspNetCore.Mvc;

namespace WeCan.Api.Features.Login.SignIn;

/// <summary>
/// The fields a person fills in on the sign-in page. The authorization request's own parameters travel beside them
/// as hidden fields and are read and validated by the token server, not bound here.
/// </summary>
public sealed class SignInForm
{
    /// <summary>The account's verified email address or phone number, as typed.</summary>
    [FromForm(Name = "login")]
    public string? Login { get; init; }

    /// <summary>The account password. Never logged, stored or written back into the page.</summary>
    [FromForm(Name = "password")]
    public string? Password { get; init; }

    /// <summary>
    /// On the device-limit page: <c>replace</c> to sign out the chosen device and continue, or <c>cancel</c> to stop
    /// and keep every device signed in.
    /// </summary>
    [FromForm(Name = "action")]
    public string? Action { get; init; }

    /// <summary>On the device-limit page: the single-use token that proves the password was just accepted.</summary>
    [FromForm(Name = "selection")]
    public string? Selection { get; init; }

    /// <summary>On the device-limit page: the session chosen to sign out.</summary>
    [FromForm(Name = "session")]
    public Guid? Session { get; init; }
}
