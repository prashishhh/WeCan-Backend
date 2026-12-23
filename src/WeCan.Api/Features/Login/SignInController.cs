using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Primitives;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using WeCan.Api.Features.Login.SignIn;
using WeCan.Application.Features.Login.GetSignInPage;
using WeCan.Application.Features.Login.ReplaceDevice;
using WeCan.Application.Features.Login.SignIn;
using static OpenIddict.Abstractions.OpenIddictConstants;
using SignInResult = WeCan.Application.Features.Login.SignIn.SignInResult;

namespace WeCan.Api.Features.Login;

/// <summary>
/// The sign-in page the app opens in the system browser (decision 0003). It is served at the token server's
/// authorization endpoint: the token server checks the request first, then this controller shows the form and, once
/// the password is right, asks the token server to send an authorization code back to the app.
/// </summary>
/// <remarks>
/// <para>
/// This is an HTML page for a browser, not a JSON API, so it is not an <see cref="ApiControllerAttribute"/>. A
/// reviewed anonymous endpoint: it is rate limited per client address, and sign-in attempts are also limited per
/// network and per email address or phone number across all servers.
/// </para>
/// <para>
/// No sign-in cookie is kept. Each authorization request asks for the password, so nothing in the browser can sign
/// in again later. The only cookie is the anti-forgery cookie, which is HTTP-only and same-site strict.
/// </para>
/// </remarks>
[Route("connect/authorize")]
// Listed in the reviewed contract like every route; API explorer shows only API controllers unless asked.
[ApiExplorerSettings(IgnoreApi = false)]
[AllowAnonymous]
[EnableRateLimiting(RateLimits.SignIn)]
[ValidatedAuthorizationRequest]
public sealed class SignInController(
    GetSignInPageHandler getSignInPageHandler,
    SignInHandler signInHandler,
    ReplaceDeviceHandler replaceDeviceHandler) : ControllerBase
{
    private const string HtmlContentType = "text/html; charset=utf-8";
    private const string AuthenticationType = "WeCan.Password";

    // The session claim in every token, which the token server checks on each code and refresh.
    private const string SessionClaim = "sid";

    // Field names of this page. A copy of any of them in the authorization request is never echoed back.
    private static readonly HashSet<string> PageFields =
        new(["login", "password", "action", "selection", "session"], StringComparer.Ordinal);

    /// <summary>Shows the sign-in form for a valid authorization request.</summary>
    [HttpGet(Name = "GetSignInPage")]
    [EndpointSummary("Show the WeCan sign-in page for a valid authorization request.")]
    [EndpointDescription("Opened by the app in the system browser with an OAuth 2.0 authorization request: client_id, redirect_uri, response_type=code, scope, state, code_challenge and code_challenge_method=S256. The token server rejects an invalid request before this page is shown. An optional login_hint with an email address or an international phone number fills in the form. With prompt=none the app is sent login_required, because signing in always needs the password.")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/html")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> GetSignInPageAsync([FromServices] IAntiforgery antiforgery,
        CancellationToken cancellationToken)
    {
        var request = HttpContext.GetOpenIddictServerRequest()!;
        if (request.HasPromptValue(PromptValues.None))
        {
            return LoginRequired();
        }

        var page = await getSignInPageHandler.HandleAsync(new GetSignInPageQuery(request.LoginHint),
            cancellationToken);
        return Page(antiforgery, request, StatusCodes.Status200OK, page.Login, message: null);
    }

    /// <summary>
    /// Checks the email address or phone number and the password, or the device chosen to sign out, then returns to
    /// the app with an authorization code for a new device session.
    /// </summary>
    [HttpPost(Name = "SignIn")]
    [Consumes("application/x-www-form-urlencoded")]
    [RequestSizeLimit(16 * 1024)]
    [RequestFormLimits(ValueCountLimit = 32, KeyLengthLimit = 64, ValueLengthLimit = 4096)]
    [EndpointSummary("Sign in with an email address or phone number and a password from the sign-in page.")]
    [EndpointDescription("Posted by the sign-in page with login (an email address or an international phone number), password, the anti-forgery field and the authorization request repeated as hidden fields. On success a device session starts and the browser is redirected to the app's registered return address with a single-use code, which the app redeems at the token endpoint with its PKCE verifier. With five devices already signed in, the answer is a page to choose one to sign out: posting it again with action=replace, the single-use selection field (valid 5 minutes) and the chosen session signs that device out and this one in; action=cancel returns access_denied to the app and changes nothing. A wrong password and an unknown address or number give the same page. Attempts are limited to 20 per network address and 10 per email address or phone number in 15 minutes, counted across all servers; a limited attempt returns 429 with Retry-After. A correct password for an account that may not sign in returns 403.")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/html")]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest, "text/html")]
    [ProducesResponseType(typeof(string), StatusCodes.Status403Forbidden, "text/html")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(string), StatusCodes.Status429TooManyRequests, "text/html")]
    public async Task<IActionResult> SignInAsync([FromForm] SignInForm form, [FromServices] IAntiforgery antiforgery,
        [FromServices] IOpenIddictScopeManager scopes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);
        var request = HttpContext.GetOpenIddictServerRequest()!;
        var login = form.Login?.Trim() is { Length: > 0 and <= 254 } typed ? typed : null;

        // The posted anti-forgery field must match the cookie. Another site's form carries neither, so nothing it
        // posts is looked at, the password included.
        if (!await antiforgery.IsRequestValidAsync(HttpContext))
        {
            return Page(antiforgery, request, StatusCodes.Status400BadRequest, login,
                "This page expired. Enter your email or phone number and password again.");
        }

        if (request.HasPromptValue(PromptValues.None))
        {
            return LoginRequired();
        }

        var device = new SignInDevice(request.ClientId!, [.. request.GetScopes()],
            DeviceLabel.FromUserAgent(Request.Headers.UserAgent.ToString()));
        SignInResult result;
        if (form.Selection is not null || form.Action is not null)
        {
            if (string.Equals(form.Action, "cancel", StringComparison.Ordinal))
            {
                return Cancelled();
            }

            result = await replaceDeviceHandler.HandleAsync(new ReplaceDeviceCommand(form.Selection, form.Session,
                device), cancellationToken);
        }
        else
        {
            result = await signInHandler.HandleAsync(new SignInCommand(form.Login, form.Password,
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown", device), cancellationToken);
        }

        switch (result)
        {
            case SignInResult.SignedIn signedIn:
                return SignIn(await PrincipalAsync(signedIn, request, scopes, cancellationToken),
                    OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
            case SignInResult.DeviceLimitReached full:
                return DeviceChoice(antiforgery, request, full);
            case SignInResult.SelectionExpired:
                return Page(antiforgery, request, StatusCodes.Status400BadRequest, login: null,
                    "That choice expired or was already used. Sign in again.");
            case SignInResult.InvalidCredentials:
                return Page(antiforgery, request, StatusCodes.Status200OK, login,
                    "That email or phone number and password don't match. Check them and try again.");
            case SignInResult.AccountUnavailable:
                return Page(antiforgery, request, StatusCodes.Status403Forbidden, login,
                    "This account can't sign in right now. Contact WeCan support for help.");
            case SignInResult.Limited limited:
                var seconds = Math.Max(1, (int)Math.Ceiling(limited.RetryAfter.TotalSeconds));
                Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
                return Page(antiforgery, request, StatusCodes.Status429TooManyRequests, login,
                    $"Too many sign-in attempts. Wait {Math.Max(1, (seconds + 59) / 60)} minutes, then try again.");
            default:
                throw new InvalidOperationException("Unexpected sign-in result.");
        }
    }

    /// <summary>
    /// Builds the identity the token server turns into tokens: the account identifier as subject, the device session,
    /// the session's authorization, the scopes the request asked for (already checked against the client's
    /// permissions) and the API audiences those scopes grant. Only the access token carries claims; no identity token
    /// is issued.
    /// </summary>
    private static async Task<ClaimsPrincipal> PrincipalAsync(SignInResult.SignedIn signedIn,
        OpenIddictRequest request, IOpenIddictScopeManager scopes, CancellationToken cancellationToken)
    {
        var identity = new ClaimsIdentity(AuthenticationType, Claims.Name, Claims.Role);
        identity.SetClaim(Claims.Subject, signedIn.UserId.ToString("D"));
        identity.SetClaim(SessionClaim, signedIn.SessionId.ToString("D"));
        identity.SetAuthorizationId(signedIn.AuthorizationId);
        identity.SetScopes(request.GetScopes());
        var resources = new List<string>();
        await foreach (var resource in scopes.ListResourcesAsync(identity.GetScopes(), cancellationToken))
        {
            resources.Add(resource);
        }

        identity.SetResources(resources);
        identity.SetDestinations(static _ => [Destinations.AccessToken]);
        return new ClaimsPrincipal(identity);
    }

    /// <summary>Returns <c>login_required</c> to the app, because signing in always needs the password.</summary>
    private ForbidResult LoginRequired() => Forbid(new AuthenticationProperties(new Dictionary<string, string?>
    {
        [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.LoginRequired,
        [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "Signing in needs the password."
    }), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

    /// <summary>Returns <c>access_denied</c> to the app after the person cancelled. Nothing was changed.</summary>
    private ForbidResult Cancelled() => Forbid(new AuthenticationProperties(new Dictionary<string, string?>
    {
        [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.AccessDenied,
        [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "The sign-in was cancelled."
    }), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

    private ContentResult Page(IAntiforgery antiforgery, OpenIddictRequest request, int status, string? login,
        string? message)
    {
        var (fieldName, token, hidden) = Prepare(antiforgery, request);
        return Html(status, SignInPageView.Render(Request.PathBase + Request.Path, hidden, fieldName, token, login,
            message));
    }

    private ContentResult DeviceChoice(IAntiforgery antiforgery, OpenIddictRequest request,
        SignInResult.DeviceLimitReached full)
    {
        var (fieldName, token, hidden) = Prepare(antiforgery, request);
        return Html(StatusCodes.Status200OK, SignInPageView.RenderDeviceChoice(Request.PathBase + Request.Path, hidden,
            fieldName, token, full.SelectionToken,
            full.Sessions.Select(session => (session.Id, session.DeviceLabel, session.SignedInAt, session.LastUsedAt))));
    }

    /// <summary>
    /// Sets the page's security headers and returns the anti-forgery field and the request parameters to repeat.
    /// </summary>
    private (string FieldName, string Token, List<KeyValuePair<string, string>> Hidden) Prepare(
        IAntiforgery antiforgery, OpenIddictRequest request)
    {
        // Private, never cached or framed, and never sent on as a referrer: the address carries the request's state.
        var headers = Response.Headers;
        headers.CacheControl = "no-store";
        headers.Pragma = "no-cache";
        headers.ContentSecurityPolicy = SignInPageView.ContentSecurityPolicy;
        headers.XFrameOptions = "DENY";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";

        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        var hidden = new List<KeyValuePair<string, string>>();
        foreach (var (name, parameter) in request.GetParameters())
        {
            if (PageFields.Contains(name) || name == tokens.FormFieldName)
            {
                continue;
            }

            // Form and query parameters arrive as one string, or as several when a name repeats.
            hidden.AddRange(((StringValues)parameter).OfType<string>().Select(value => KeyValuePair.Create(name, value)));
        }

        return (tokens.FormFieldName, tokens.RequestToken!, hidden);
    }

    private static ContentResult Html(int status, string content) =>
        new() { StatusCode = status, ContentType = HtmlContentType, Content = content };
}
