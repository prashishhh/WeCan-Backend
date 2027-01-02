using System.Security.Claims;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using OpenIddict.Abstractions;
using OpenIddict.Client.AspNetCore;
using OpenIddict.Server.AspNetCore;
using WeCan.Api.Common;
using WeCan.Api.Features.Login.SignIn;
using WeCan.Api.Features.Users.AccountPage;
using WeCan.Application.Features.Login.ConfirmSession;
using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Application.Features.Login.GetSignInPage;
using WeCan.Application.Features.Login.ReplaceDevice;
using WeCan.Application.Features.Login.SignIn;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Users.CancelAccountDeletion;
using WeCan.Application.Features.Users.ReactivateAccount;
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
/// No sign-in cookie is kept. Each authorization request asks for the password or a provider sign-in, so nothing in
/// the browser can sign in again later. The anti-forgery cookie is HTTP-only and same-site strict; the provider
/// ticket cookie lives five minutes and is removed on first use.
/// </para>
/// <para>
/// When Google or Apple is configured the page also offers it, and the app may name one in the request to skip the
/// page. Choosing one sends the browser there through the OpenIddict
/// client, and the callback returns it here with a one-time ticket bound to this exact request. A linked account is
/// then admitted like a password sign-in. A new person is sent back to the app with a one-time
/// <c>registration_code</c> instead of an authorization code, which the app redeems with its PKCE verifier to
/// continue sign-up. An identity is never linked to an account by email address: when its verified address already
/// belongs to an account, the page offers to link it once that account's password is entered, through a single-use
/// offer in a five-minute cookie bound to this request.
/// </para>
/// <para>
/// Opened with <c>session_confirmation</c>, the page confirms who is using a device that is already signed in, and
/// signs nobody in.
/// </para>
/// </remarks>
[Route("connect/authorize")]
// Listed in the reviewed contract like every route; API explorer shows only API controllers unless asked.
[ApiExplorerSettings(IgnoreApi = false)]
[AllowAnonymous]
[EnableRateLimiting(RateLimits.SignIn)]
[ValidatedAuthorizationRequest]
public sealed partial class SignInController(
    GetSignInPageHandler getSignInPageHandler,
    SignInHandler signInHandler,
    ReplaceDeviceHandler replaceDeviceHandler,
    ExternalSignInHandler externalSignInHandler,
    CancelAccountDeletionHandler cancelAccountDeletionHandler,
    ReactivateAccountHandler reactivateAccountHandler,
    ConfirmSessionHandler confirmSessionHandler,
    ExternalSignInAvailability availability) : ControllerBase
{
    private const string HtmlContentType = "text/html; charset=utf-8";
    private const string AuthenticationType = "WeCan.Password";

    // The session claim in every token, which the token server checks on each code and refresh.
    private const string SessionClaim = "sid";

    // The provider parameter: posted by the page's provider buttons, sent by the app to skip the page, and returned to
    // the app with a sign-up code. Its values name the provider.
    private const string ProviderParameter = "provider";
    private const string GoogleProvider = "google";
    private const string AppleProvider = "apple";

    // The parameter that carries a sign-up handoff code to the app's return address.
    private const string RegistrationCodeParameter = "registration_code";

    // The page action that sends the person to the app's own forgot-password screens.
    private const string ForgotPasswordAction = "forgot-password";

    // The parameter that tells the app a password reset was asked for, and its only value.
    private const string PasswordResetParameter = "password_reset";
    private const string PasswordResetRequested = "requested";

    private const string MismatchMessage =
        "That email or phone number and password don't match. Check them and try again.";

    // Field names of this page. A copy of any of them in the authorization request is never echoed back.
    private static readonly HashSet<string> PageFields =
        new(["login", "password", "action", "selection", "session", ProviderParameter, "deletion",
            "reactivation"], StringComparer.Ordinal);

    /// <summary>Shows the sign-in form for a valid authorization request.</summary>
    [HttpGet(Name = "GetSignInPage")]
    [EndpointSummary("Show the WeCan sign-in page for a valid authorization request.")]
    [EndpointDescription("Opened by the app in the system browser with an OAuth 2.0 authorization request: client_id, redirect_uri, response_type=code, scope, state, code_challenge and code_challenge_method=S256. The token server rejects an invalid request before this page is shown. An optional login_hint with an email address or an international phone number fills in the form. An optional provider=google or provider=apple skips the page and redirects the browser straight to that provider; a repeated, unknown or unconfigured value shows the page, and so does the return after the person cancelled there. With prompt=none the app is sent login_required, because signing in always needs the password or a provider sign-in. When the browser returns from Google or Apple with its single-use ticket for this request, a linked account is signed in as after a password (a code, the device choice or 403), a new person is redirected to the app's return address with registration_code, state and provider (google or apple, the one the person used) instead of a code, and a provider address that another account already uses shows the page with an offer to link the provider by signing in to that account with its password, kept for 5 minutes in an HTTP-only cookie. With session_confirmation, the value from POST /api/v1/sessions/current/confirmation, the page confirms who is using a device that is already signed in instead: it takes the password, Google or Apple of that same account, starts no session and redirects to the app's return address with confirmation_code and state, or with error=access_denied after Cancel, or with error=invalid_request when the confirmation is unknown, used or expired. Another account changes nothing and shows a message.")]
    [ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/html")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(typeof(string), StatusCodes.Status403Forbidden, "text/html")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> GetSignInPageAsync([FromServices] IAntiforgery antiforgery,
        [FromServices] IOpenIddictScopeManager scopes, CancellationToken cancellationToken)
    {
        var request = HttpContext.GetOpenIddictServerRequest()!;
        // Taken before anything else, so the ticket is gone from the browser whatever this request leads to.
        var ticket = ExternalSignInCookie.Take(HttpContext);
        if (request.HasPromptValue(PromptValues.None))
        {
            return LoginRequired();
        }

        if (IsConfirmation(request))
        {
            return await OpenConfirmationAsync(antiforgery, request, ticket, cancellationToken);
        }

        if (ticket is not null)
        {
            var outcome = await externalSignInHandler.HandleAsync(new ExternalSignInCommand(ticket,
                ExternalSignInCookie.Binding(ExternalSignInCookie.PathAndQuery(Request)), request.CodeChallenge,
                Device(request), LinkOfferCookie.Binding(request)), cancellationToken);
            switch (outcome)
            {
                case ExternalSignInResult.Account account:
                    return await AdmittedAsync(account.Admission, antiforgery, request, scopes, login: null,
                        cancellationToken);
                case ExternalSignInResult.SignUp signUp:
                    return HandOff(request, signUp);
                case ExternalSignInResult.AddressInUse inUse:
                    LinkOfferCookie.Set(Response, inUse.Offer, inUse.OfferExpiresAt);
                    return Page(antiforgery, request, StatusCodes.Status200OK, login: null,
                        $"A WeCan account already uses this {inUse.ProviderName} account's email. To link {inUse.ProviderName} to it, sign in to it now with its email or phone number and password.");
                case ExternalSignInResult.TicketRejected:
                    // An old, used or foreign ticket: the page is shown as if the browser had none.
                    break;
                default:
                    throw new InvalidOperationException("Unexpected provider sign-in result.");
            }
        }

        if (ChosenProvider() is { } providerName)
        {
            return ProviderChallenge(antiforgery, request, providerName);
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
    [EndpointDescription("Posted by the sign-in page with login (an email address or an international phone number), password, the anti-forgery field and the authorization request repeated as hidden fields. Posting provider=google or provider=apple instead, when that provider is configured, redirects the browser to it; nothing typed is sent. On success a device session starts and the browser is redirected to the app's registered return address with a single-use code, which the app redeems at the token endpoint with its PKCE verifier. With five devices already signed in, the answer is a page to choose one to sign out: posting it again with action=replace, the single-use selection field (valid 5 minutes) and the chosen session signs that device out and this one in; action=cancel returns access_denied to the app and changes nothing. A wrong password and an unknown address or number give the same page. Attempts are limited to 20 per network address and 10 per email address or phone number in 15 minutes, counted across all servers; a limited attempt returns 429 with Retry-After. A correct password for an account that may not sign in returns 403. Posting action=forgot-password instead checks nothing and redirects the browser to the app's registered return address with password_reset=requested, the request's state and, when one was typed, the login as login_hint, so the app opens its own forgot-password screens. When the browser holds an offer to link Google or Apple from this request, a correct password for the active account that has the provider's address links the provider to it before the sign-in continues, and the account's email gets a notice; the offer works once. When the request carries session_confirmation, the same fields confirm who is using the signed-in device: the answer is a redirect with confirmation_code and state, no session starts, nothing is linked, and action=cancel returns access_denied.")]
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
            const string expired = "This page expired. Enter your email or phone number and password again.";
            return IsConfirmation(request)
                ? ConfirmationPage(antiforgery, request, StatusCodes.Status400BadRequest, login, expired)
                : Page(antiforgery, request, StatusCodes.Status400BadRequest, login, expired);
        }

        if (request.HasPromptValue(PromptValues.None))
        {
            return LoginRequired();
        }

        if (IsConfirmation(request))
        {
            return await PostConfirmationAsync(form, antiforgery, request, login, cancellationToken);
        }

        // Forgot password: nothing is checked or recorded, and the password field, if filled in, is ignored. The app
        // runs the reset with its own screens and then opens a new sign-in request.
        if (string.Equals(form.Action, ForgotPasswordAction, StringComparison.Ordinal) && form.Selection is null
            && form.Deletion is null && form.Reactivation is null && form.Provider is null)
        {
            return PasswordResetHandOff(request, login);
        }

        if (form.Provider is not null)
        {
            return ConfiguredProvider(form.Provider) is { } providerName
                ? ProviderChallenge(antiforgery, request, providerName)
                : Page(antiforgery, request, StatusCodes.Status400BadRequest, login: null,
                    "That sign-in option isn't available. Sign in with your email or phone number and password.");
        }

        var device = Device(request);
        SignInResult result;
        if (form.Deletion is not null)
        {
            // Only an explicit choice keeps the account; anything else leaves the deletion as it is.
            if (!string.Equals(form.Action, "keep-account", StringComparison.Ordinal))
            {
                return Cancelled();
            }

            result = await cancelAccountDeletionHandler.HandleAsync(
                new CancelAccountDeletionCommand(form.Deletion, device), cancellationToken);
        }
        else if (form.Reactivation is not null)
        {
            // Only an explicit choice reactivates the account; anything else leaves it deactivated.
            if (!string.Equals(form.Action, "reactivate", StringComparison.Ordinal))
            {
                return Cancelled();
            }

            result = await reactivateAccountHandler.HandleAsync(
                new ReactivateAccountCommand(form.Reactivation, device), cancellationToken);
        }
        else if (form.Selection is not null || form.Action is not null)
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
            var offer = LinkOfferCookie.Read(Request);
            result = await signInHandler.HandleAsync(new SignInCommand(form.Login, form.Password,
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown", device,
                offer is null ? null : new LinkOffer(offer, LinkOfferCookie.Binding(request))), cancellationToken);

            // A wrong password or a limited attempt keeps the offer for another try while it lives; any other answer
            // means the password was right, and the offer has been used or refused.
            if (offer is not null && result is not (SignInResult.InvalidCredentials or SignInResult.Limited))
            {
                LinkOfferCookie.Delete(HttpContext);
            }
        }

        return await AdmittedAsync(result, antiforgery, request, scopes, login, cancellationToken);
    }

    /// <summary>
    /// Answers a sign-in result: the code for the app, the device choice or a page with the reason. A password
    /// sign-in and a provider sign-in of a linked account end here alike.
    /// </summary>
    private async Task<IActionResult> AdmittedAsync(SignInResult result, IAntiforgery antiforgery,
        OpenIddictRequest request, IOpenIddictScopeManager scopes, string? login, CancellationToken cancellationToken)
    {
        switch (result)
        {
            case SignInResult.SignedIn signedIn:
                return SignIn(await PrincipalAsync(signedIn, request, scopes, cancellationToken),
                    OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
            case SignInResult.DeviceLimitReached full:
                return DeviceChoice(antiforgery, request, full);
            case SignInResult.DeletionPending pending:
                return DeletionChoice(antiforgery, request, pending);
            case SignInResult.Deactivated deactivated:
                return ReactivationChoice(antiforgery, request, deactivated);
            case SignInResult.SelectionExpired:
                return Page(antiforgery, request, StatusCodes.Status400BadRequest, login: null,
                    "That choice expired or was already used. Sign in again.");
            case SignInResult.InvalidCredentials:
                return Page(antiforgery, request, StatusCodes.Status200OK, login, MismatchMessage);
            case SignInResult.Restricted restricted:
                var (field, token, _) = Prepare(antiforgery, request);
                return Html(StatusCodes.Status403Forbidden, AccountPageView.Render(
                    Request.PathBase + AccountPageView.Path, field, token, restricted.Visit, message: null));
            case SignInResult.AccountUnavailable:
                return Page(antiforgery, request, StatusCodes.Status403Forbidden, login,
                    "This account can't sign in right now. Contact WeCan support for help.");
            case SignInResult.Limited limited:
                return Page(antiforgery, request, StatusCodes.Status429TooManyRequests, login,
                    LimitedMessage(limited.RetryAfter));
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

    private SignInDevice Device(OpenIddictRequest request) => new(request.ClientId!, [.. request.GetScopes()],
        DeviceLabel.FromUserAgent(Request.Headers.UserAgent.ToString()));

    /// <summary>
    /// The provider the person already chose in the app, which skips the page, or null. The address the provider
    /// returns to leaves the parameter out, so a person who cancels there gets the page instead of being sent out
    /// again.
    /// </summary>
    private string? ChosenProvider() =>
        Request.Query[ProviderParameter] is [{ } chosen] ? ConfiguredProvider(chosen) : null;

    /// <summary>The OpenIddict client's name of a chosen provider, or null when it is unknown or not configured.</summary>
    private string? ConfiguredProvider(string provider) => provider switch
    {
        GoogleProvider when availability.Google => Infrastructure.DependencyInjection.GoogleProviderName,
        AppleProvider when availability.Apple => Infrastructure.DependencyInjection.AppleProviderName,
        _ => null
    };

    /// <summary>
    /// Sends the browser to the provider through the OpenIddict client. The client keeps this request's address in its
    /// protected state, and the callback returns the browser to it, so the token server checks the request again.
    /// </summary>
    private ChallengeResult ProviderChallenge(IAntiforgery antiforgery, OpenIddictRequest request, string providerName)
    {
        var fieldName = antiforgery.GetTokens(HttpContext).FormFieldName;
        var parameters = new List<KeyValuePair<string, string?>>();
        foreach (var (name, parameter) in request.GetParameters())
        {
            if (PageFields.Contains(name) || name == fieldName)
            {
                continue;
            }

            parameters.AddRange(((StringValues)parameter).OfType<string>()
                .Select(value => KeyValuePair.Create(name, (string?)value)));
        }

        var properties = new AuthenticationProperties(new Dictionary<string, string?>
        {
            [OpenIddictClientAspNetCoreConstants.Properties.ProviderName] = providerName
        })
        {
            RedirectUri = $"{Request.PathBase}{Request.Path}{QueryString.Create(parameters)}"
        };
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return Challenge(properties, OpenIddictClientAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>
    /// Returns a new person to the app with a one-time sign-up code instead of an authorization code. The address is
    /// the request's registered return address, already checked by the token server, and the request's state goes
    /// with it so the app can match the answer to its request. The provider the person used is named, so the app can
    /// go straight back to it after the sign-up.
    /// </summary>
    private RedirectResult HandOff(OpenIddictRequest request, ExternalSignInResult.SignUp signUp)
    {
        var parameters = new Dictionary<string, string?>
        {
            [RegistrationCodeParameter] = signUp.HandoffCode,
            [ProviderParameter] = signUp.ProviderName switch
            {
                Infrastructure.DependencyInjection.GoogleProviderName => GoogleProvider,
                Infrastructure.DependencyInjection.AppleProviderName => AppleProvider,
                _ => throw new InvalidOperationException("Unexpected sign-in provider.")
            }
        };
        if (request.State is { } state)
        {
            parameters[Parameters.State] = state;
        }

        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return Redirect(QueryHelpers.AddQueryString(request.RedirectUri!, parameters));
    }

    /// <summary>
    /// Returns the person to the app to reset the password there. The address is the request's registered return
    /// address, already checked by the token server. It carries <c>password_reset=requested</c>, the request's state
    /// and, when one was typed, the email address or phone number as <c>login_hint</c> to fill in the reset screen.
    /// </summary>
    private RedirectResult PasswordResetHandOff(OpenIddictRequest request, string? login)
    {
        var parameters = new Dictionary<string, string?> { [PasswordResetParameter] = PasswordResetRequested };
        if (request.State is { } state)
        {
            parameters[Parameters.State] = state;
        }

        if (login is not null)
        {
            parameters[Parameters.LoginHint] = login;
        }

        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return Redirect(QueryHelpers.AddQueryString(request.RedirectUri!, parameters));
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
            message, availability.Google, availability.Apple));
    }

    private ContentResult DeviceChoice(IAntiforgery antiforgery, OpenIddictRequest request,
        SignInResult.DeviceLimitReached full)
    {
        var (fieldName, token, hidden) = Prepare(antiforgery, request);
        return Html(StatusCodes.Status200OK, SignInPageView.RenderDeviceChoice(Request.PathBase + Request.Path, hidden,
            fieldName, token, full.SelectionToken,
            full.Sessions.Select(session => (session.Id, session.DeviceLabel, session.SignedInAt, session.LastUsedAt))));
    }

    private ContentResult DeletionChoice(IAntiforgery antiforgery, OpenIddictRequest request,
        SignInResult.DeletionPending pending)
    {
        var (fieldName, token, hidden) = Prepare(antiforgery, request);
        return Html(StatusCodes.Status200OK, SignInPageView.RenderDeletionChoice(Request.PathBase + Request.Path,
            hidden, fieldName, token, pending.CancelToken, pending.DeletesAt));
    }

    private ContentResult ReactivationChoice(IAntiforgery antiforgery, OpenIddictRequest request,
        SignInResult.Deactivated deactivated)
    {
        var (fieldName, token, hidden) = Prepare(antiforgery, request);
        return Html(StatusCodes.Status200OK, SignInPageView.RenderReactivationChoice(Request.PathBase + Request.Path,
            hidden, fieldName, token, deactivated.ReactivationToken));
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
