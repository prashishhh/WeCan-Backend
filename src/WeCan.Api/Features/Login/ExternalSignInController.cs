using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OpenIddict.Abstractions;
using OpenIddict.Client.AspNetCore;
using WeCan.Api.Common;
using WeCan.Application.Features.Login.CompleteAppleSignIn;
using WeCan.Application.Features.Login.CompleteGoogleSignIn;
using WeCan.Application.Features.Login.ExternalSignIn;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace WeCan.Api.Features.Login;

/// <summary>
/// Where Google and Apple send the browser back after the person signs in there. The OpenIddict client has already
/// checked the answer: the state and its browser-bound correlation cookie, the nonce, the authorization code exchange
/// and the provider's signed identity token. This controller turns the confirmed identity into a one-time ticket and
/// returns the browser to the authorization request that started the sign-in, which decides what the identity leads
/// to.
/// </summary>
/// <remarks>
/// <para>
/// Reviewed anonymous endpoints: the provider's answer is their only input, they are rate limited per client
/// address, and they never sign anyone in by themselves. The ticket travels in an HTTP-only cookie and works once,
/// only for the request it was issued for, and only for five minutes.
/// </para>
/// <para>
/// Google redirects with a query string; Apple posts a form, so its callback accepts POST without the sign-in page's
/// anti-forgery field, which Apple cannot send. The OpenIddict state token and correlation cookie protect both.
/// </para>
/// <para>
/// The return address comes from the OpenIddict client's state token, which only this server can create and read,
/// and must be the authorization endpoint or the account page. Without the token server or the provider's configuration the route
/// answers 404.
/// </para>
/// </remarks>
[Route("connect/callback")]
[ApiExplorerSettings(IgnoreApi = false)]
[AllowAnonymous]
[EnableRateLimiting(RateLimits.SignIn)]
[RequiresTokenServer]
public sealed class ExternalSignInController(
    CompleteGoogleSignInHandler completeGoogleSignInHandler,
    CompleteAppleSignInHandler completeAppleSignInHandler,
    ExternalSignInAvailability availability) : ControllerBase
{
    private const string HtmlContentType = "text/html; charset=utf-8";

    // The only places a sign-in may return to, below the path base: the authorization endpoint and the account page.
    private const string AuthorizePath = "/connect/authorize?";
    private const string AccountPagePath = "/account";

    /// <summary>Finishes a Google sign-in and returns the browser to the sign-in page's authorization request.</summary>
    [HttpGet("google", Name = "CompleteGoogleSignIn")]
    [EndpointSummary("Receive the person back from Google and continue the sign-in.")]
    [EndpointDescription("Google's redirect after sign-in, with code and state, or error when the person cancelled. The server exchanges the code with Google, checks the signed identity token, stores a single-use ticket valid for 5 minutes in an HTTP-only cookie and redirects to the authorization request that started the sign-in. That request signs in an account linked to the Google identity, starts a sign-up for a new person, or asks the person to sign in with their password when another account already uses the Google address. A cancelled or failed Google sign-in returns to the sign-in page, or shows a page asking the person to return to the app. Not called by the app. Returns 404 when Google sign-in is not configured.")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest, "text/html")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> CompleteGoogleSignInAsync(CancellationToken cancellationToken) =>
        availability.Google
            ? await CompleteAsync(Infrastructure.DependencyInjection.GoogleProviderName, "Google",
                completeGoogleSignInHandler.HandleAsync, cancellationToken)
            : NotFound();

    /// <summary>Finishes an Apple sign-in and returns the browser to the sign-in page's authorization request.</summary>
    [HttpPost("apple", Name = "CompleteAppleSignIn")]
    [Consumes("application/x-www-form-urlencoded")]
    [RequestSizeLimit(16 * 1024)]
    [RequestFormLimits(ValueCountLimit = 16, KeyLengthLimit = 64, ValueLengthLimit = 8192)]
    [EndpointSummary("Receive the person back from Apple and continue the sign-in.")]
    [EndpointDescription("Apple's form post after sign-in, with code, state and id_token (and user on the first sign-in, which is ignored), or error when the person cancelled. The server exchanges the code with Apple using a client assertion signed with the Sign in with Apple key, checks the signed identity token, stores a single-use ticket valid for 5 minutes in an HTTP-only cookie and redirects to the authorization request that started the sign-in, which continues as for Google. Apple may share a private relay address or no address. Not called by the app. Returns 404 when Apple sign-in is not configured.")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest, "text/html")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> CompleteAppleSignInAsync(CancellationToken cancellationToken) =>
        availability.Apple
            ? await CompleteAsync(Infrastructure.DependencyInjection.AppleProviderName, "Apple",
                completeAppleSignInHandler.HandleAsync, cancellationToken)
            : NotFound();

    /// <summary>
    /// Reads the validated answer of <paramref name="providerName"/>, stores it as a ticket and returns the browser to
    /// its authorization request.
    /// </summary>
    private async Task<IActionResult> CompleteAsync(string providerName, string displayName,
        Func<ProviderAnswer, CancellationToken, Task<ProviderAnswerResult>> accept, CancellationToken cancellationToken)
    {
        var result = await HttpContext.AuthenticateAsync(OpenIddictClientAspNetCoreDefaults.AuthenticationScheme);
        var returnTo = result.Properties?.RedirectUri;
        var known = returnTo is not null
            && (returnTo.StartsWith($"{Request.PathBase}{AuthorizePath}", StringComparison.Ordinal)
                || string.Equals(returnTo, $"{Request.PathBase}{AccountPagePath}", StringComparison.Ordinal));

        // An answer at one provider's callback must come from that provider's registration.
        if (!result.Succeeded || result.Principal is not { } principal
            || principal.GetClaim(Claims.Private.ProviderName) != providerName)
        {
            // Cancelled at the provider, or an answer that failed a check. The sign-in page is shown again when the
            // request it came from is known; nothing about the failure is shown or kept.
            return known ? LocalRedirect(returnTo!) : Problem(displayName);
        }

        if (!known)
        {
            return Problem(displayName);
        }

        // Google sends email_verified as a boolean and Apple, on some answers, as the string "true"; both arrive
        // here as the claim value "true".
        var verified = string.Equals(principal.GetClaim(Claims.EmailVerified), "true",
            StringComparison.OrdinalIgnoreCase);
        // Apple's refresh token is kept, encrypted, only so that access can be revoked when the account is deleted.
        var refreshToken = providerName == Infrastructure.DependencyInjection.AppleProviderName
            ? result.Properties!.GetTokenValue(OpenIddictClientAspNetCoreConstants.Tokens.RefreshToken)
            : null;
        var accepted = await accept(new ProviderAnswer(principal.GetClaim(Claims.Subject),
            principal.GetClaim(Claims.Email), verified, ExternalSignInCookie.Binding(returnTo!), refreshToken),
            cancellationToken);
        if (accepted is not ProviderAnswerResult.Accepted ticket)
        {
            return Problem(displayName);
        }

        ExternalSignInCookie.Set(Response, ticket.Ticket, ticket.ExpiresAt);
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return LocalRedirect(returnTo!);
    }

    // A short page instead of the API's problem details: the person is in a browser, not the app.
    private ContentResult Problem(string displayName)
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
            Content = SignInPageView.RenderNotice($"{displayName} sign-in didn't finish",
                "Return to the WeCan app and try again.")
        };
    }
}
