namespace WeCan.Domain.Features.Login;

/// <summary>
/// Rules for confirming who is using a signed-in device before a sensitive change, without a second session.
/// </summary>
/// <remarks>
/// The app starts a confirmation for its own session, the person proves who they are on the sign-in page, and the app
/// redeems the code the page returns. The code passes through a redirect, so it is bound to the PKCE challenge of the
/// page's request, like a sign-up handoff code. A confirmation never extends a session and changes no token.
/// </remarks>
public static class SessionConfirmationRules
{
    /// <summary>How long the person has to prove who they are after the app asked.</summary>
    public static readonly TimeSpan ConfirmationLifetime = TimeSpan.FromMinutes(5);

    /// <summary>How long the app has to redeem the code from the sign-in page. It works once.</summary>
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(2);

    /// <summary>How long a confirmed session counts as recently signed in, the same time as after a sign-in.</summary>
    public static readonly TimeSpan RecentConfirmation = SignInMethodRules.RecentSignIn;
}
