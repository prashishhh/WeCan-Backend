using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OpenIddict.Abstractions;
using OpenIddict.Client.AspNetCore;
using WeCan.Application.Features.Login.CompleteGoogleSignIn;
using WeCan.Application.Features.Login.ExternalSignIn;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace WeCan.Api.Features.Login;

/// <summary>
/// Where Google sends the browser back after the person signs in there. The OpenIddict client has already checked
/// the answer: the state, the nonce, the authorization code exchange and Google's signed identity token. This
/// controller turns the confirmed identity into a one-time ticket and returns the browser to the authorization
/// request that started the sign-in, which decides what the identity leads to.
/// </summary>
/// <remarks>
/// <para>
/// A reviewed anonymous endpoint: Google's answer is its only input, it is rate limited per client address, and it
/// never signs anyone in by itself. The ticket travels in an HTTP-only cookie and works once, only for the request it
/// was issued for, and only for five minutes.
/// </para>
/// <para>
/// The return address comes from the OpenIddict client's state token, which only this server can create and read, and
/// must be the authorization endpoint. Without the token server or a Google configuration the route answers 404.
/// </para>
/// </remarks>
[Route(Infrastructure.DependencyInjection.GoogleCallbackPath)]
[ApiExplorerSettings(IgnoreApi = false)]
[AllowAnonymous]
[EnableRateLimiting(RateLimits.SignIn)]
[RequiresTokenServer]
public sealed class ExternalSignInController(
    CompleteGoogleSignInHandler completeGoogleSignInHandler,
    ExternalSignInAvailability availability) : ControllerBase
{
    private const string HtmlContentType = "text/html; charset=utf-8";
    // The only place a sign-in may return to: the authorization endpoint, below the path base.
    private const string AuthorizePath = "/connect/authorize?";

    /// <summary>Finishes a Google sign-in and returns the browser to the sign-in page's authorization request.</summary>
    [HttpGet(Name = "CompleteGoogleSignIn")]
    [EndpointSummary("Receive the person back from Google and continue the sign-in.")]
    [EndpointDescription("Google's redirect after sign-in, with code and state, or error when the person cancelled. The server exchanges the code with Google, checks the signed identity token, stores a single-use ticket valid for 5 minutes in an HTTP-only cookie and redirects to the authorization request that started the sign-in. That request signs in an account linked to the Google identity, starts a sign-up for a new person, or asks the person to sign in with their password when another account already uses the Google address. A cancelled or failed Google sign-in returns to the sign-in page, or shows a page asking the person to return to the app. Not called by the app. Returns 404 when Google sign-in is not configured.")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest, "text/html")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> CompleteGoogleSignInAsync(CancellationToken cancellationToken)
    {
        if (!availability.Google)
        {
            return NotFound();
        }

        var result = await HttpContext.AuthenticateAsync(OpenIddictClientAspNetCoreDefaults.AuthenticationScheme);
        var returnTo = result.Properties?.RedirectUri;
        var known = returnTo is not null
            && returnTo.StartsWith($"{Request.PathBase}{AuthorizePath}", StringComparison.Ordinal);
        if (!result.Succeeded || result.Principal is not { } principal
            || principal.GetClaim(Claims.Private.ProviderName) != Infrastructure.DependencyInjection.GoogleProviderName)
        {
            // Cancelled at Google, or an answer that failed a check. The sign-in page is shown again when the
            // request it came from is known; nothing about the failure is shown or kept.
            return known ? LocalRedirect(returnTo!) : Problem();
        }

        if (!known)
        {
            return Problem();
        }

        var verified = string.Equals(principal.GetClaim(Claims.EmailVerified), "true",
            StringComparison.OrdinalIgnoreCase);
        var completed = await completeGoogleSignInHandler.HandleAsync(new CompleteGoogleSignInCommand(
            principal.GetClaim(Claims.Subject), principal.GetClaim(Claims.Email), verified,
            ExternalSignInCookie.Binding(returnTo!)), cancellationToken);
        if (completed is not CompleteGoogleSignInResult.Accepted accepted)
        {
            return Problem();
        }

        ExternalSignInCookie.Set(Response, accepted.Ticket, accepted.ExpiresAt);
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return LocalRedirect(returnTo!);
    }

    // A short page instead of the API's problem details: the person is in a browser, not the app.
    private ContentResult Problem()
    {
        var headers = Response.Headers;
        headers.CacheControl = "no-store";
        headers.ContentSecurityPolicy = SignInPageView.ContentSecurityPolicy;
        headers.XFrameOptions = "DENY";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        return new ContentResult
        {
            StatusCode = StatusCodes.Status400BadRequest,
            ContentType = HtmlContentType,
            Content = SignInPageView.RenderNotice("Google sign-in didn't finish",
                "Return to the WeCan app and try again.")
        };
    }
}
