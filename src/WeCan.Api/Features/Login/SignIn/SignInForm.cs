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
    /// and keep every device signed in. On the sign-in form: <c>forgot-password</c> to return to the app's own
    /// forgot-password screens with the typed email address or phone number.
    /// </summary>
    [FromForm(Name = "action")]
    public string? Action { get; init; }

    /// <summary>On the device-limit page: the single-use token that proves the password was just accepted.</summary>
    [FromForm(Name = "selection")]
    public string? Selection { get; init; }

    /// <summary>
    /// The provider button: <c>google</c> or <c>apple</c> to sign in with that provider instead of a password. Sent
    /// from a form of its own, so no typed value travels with it.
    /// </summary>
    [FromForm(Name = "provider")]
    public string? Provider { get; init; }

    /// <summary>
    /// On the page of an account pending deletion: the single-use token that proves the sign-in was just accepted.
    /// Posted with <c>action</c> <c>keep-account</c> to cancel the deletion and continue, or <c>keep-deletion</c> to
    /// stop and leave the deletion as it is.
    /// </summary>
    [FromForm(Name = "deletion")]
    public string? Deletion { get; init; }

    /// <summary>
    /// On the page of a deactivated account: the single-use token that proves the sign-in was just accepted. Posted
    /// with <c>action</c> <c>reactivate</c> to reactivate the account and continue, or <c>stay-deactivated</c> to stop
    /// and leave it deactivated.
    /// </summary>
    [FromForm(Name = "reactivation")]
    public string? Reactivation { get; init; }

    /// <summary>On the device-limit page: the session chosen to sign out.</summary>
    [FromForm(Name = "session")]
    public Guid? Session { get; init; }
}
