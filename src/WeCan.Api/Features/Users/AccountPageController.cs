using System.Globalization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OpenIddict.Client.AspNetCore;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Users.AccountPage;
using WeCan.Application.Features.Login.ExternalSignIn;
using WeCan.Application.Features.Login.StartPasswordReset;
using WeCan.Application.Features.Users.AccountPage;
using WeCan.Application.Features.Users.DeleteAccountOnPage;
using WeCan.Application.Features.Users.KeepAccountOnPage;
using WeCan.Application.Features.Users.OpenAccountPage;
using WeCan.Application.Features.Users.ProveAccount;
using WeCan.Application.Features.Users.SendAccountCode;
using WeCan.Application.Features.Users.SendAppeal;
using WeCan.Application.Features.Users.VerifyAccountCode;

namespace WeCan.Api.Features.Users;

/// <summary>
/// The account page on the web: deletion without the app, as Google Play requires, and what suspended and banned people
/// need, who cannot use the app (decision C42).
/// </summary>
/// <remarks>
/// <para>
/// These are HTML pages for a browser and reviewed anonymous endpoints. They are rate limited per client address, and
/// passwords and codes count toward the shared limits of sign-in and password reset.
/// </para>
/// <para>
/// Nothing here signs anybody in. A person proves who they are with the password, Google, Apple or a code. The page then
/// holds a single-use proof for the next step, which works for 15 minutes and opens nothing else. Every post needs the
/// anti-forgery field, so no other site can act for the person.
/// </para>
/// </remarks>
[Route("account")]
[ApiExplorerSettings(IgnoreApi = false)]
[AllowAnonymous]
[RequiresTokenServer]
[EnableRateLimiting(RateLimits.SignIn)]
[ProducesResponseType(typeof(string), StatusCodes.Status200OK, "text/html")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
public sealed class AccountPageController(OpenAccountPageHandler openAccountPageHandler,
    ProveAccountHandler proveAccountHandler, SendAccountCodeHandler sendAccountCodeHandler,
    VerifyAccountCodeHandler verifyAccountCodeHandler, DeleteAccountOnPageHandler deleteAccountOnPageHandler,
    KeepAccountOnPageHandler keepAccountOnPageHandler, SendAppealHandler sendAppealHandler,
    ExternalSignInAvailability availability) : ControllerBase
{
    private const int FormBytes = 16 * 1024;

    private IAntiforgery Antiforgery => HttpContext.RequestServices.GetRequiredService<IAntiforgery>();

    private string PagePath => Request.PathBase + AccountPageView.Path;

    /// <summary>Shows the page.</summary>
    [HttpGet(Name = "OpenAccountPage")]
    [EndpointSummary("Show the web page where people delete their account without the app.")]
    [EndpointDescription("An HTML page, linked from the app and from Google Play. The person proves who they are with the password, Google, Apple or a code sent to the account's own contact. When the browser returns from Google or Apple with its single-use ticket, the linked account opens at once. An identity without an account starts no sign-up here.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> OpenAccountPageAsync(CancellationToken cancellationToken) =>
        await openAccountPageHandler.HandleAsync(ExternalSignInCookie.Take(HttpContext),
            ExternalSignInCookie.Binding(PagePath), cancellationToken) is { } result
            ? Show(result)
            : Start(StatusCodes.Status200OK, message: null);

    /// <summary>Opens the account after a password, or sends the browser to Google or Apple.</summary>
    [HttpPost(Name = "ProveAccount")]
    [Consumes("application/x-www-form-urlencoded")]
    [RequestSizeLimit(FormBytes)]
    [RequestFormLimits(ValueCountLimit = 8, KeyLengthLimit = 64, ValueLengthLimit = 4096)]
    [EndpointSummary("Open the account page with an email address or phone number and a password.")]
    [EndpointDescription("Posted by the page with login, password and the anti-forgery field, or with provider=google or provider=apple. Nobody is signed in. The page shows a suspension or ban with its rule and end, whether an appeal is possible, and the deletion of the account. Attempts count toward the limits of the sign-in page.")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest, "text/html")]
    [ProducesResponseType(typeof(string), StatusCodes.Status429TooManyRequests, "text/html")]
    public async Task<IActionResult> ProveAccountAsync([FromForm] ProveAccountForm form,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);
        if (!await Antiforgery.IsRequestValidAsync(HttpContext))
        {
            return PageExpired();
        }

        if (form.Provider is null)
        {
            return Show(await proveAccountHandler.HandleAsync(form.Login, form.Password,
                HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown", cancellationToken));
        }

        var provider = form.Provider switch
        {
            "google" when availability.Google => Infrastructure.DependencyInjection.GoogleProviderName,
            "apple" when availability.Apple => Infrastructure.DependencyInjection.AppleProviderName,
            _ => null
        };
        return provider is null
            ? Start(StatusCodes.Status400BadRequest, "That option isn't available. Use your password or a code.")
            : Challenge(new AuthenticationProperties(new Dictionary<string, string?>
            {
                [OpenIddictClientAspNetCoreConstants.Properties.ProviderName] = provider
            })
            {
                RedirectUri = PagePath
            }, OpenIddictClientAspNetCoreDefaults.AuthenticationScheme);
    }

    /// <summary>Sends a code to the account's own contact.</summary>
    [HttpPost("code", Name = "SendAccountCode")]
    [SharedRateLimit(nameof(RateLimits.SharedPasswordResetSendsPerAddress))]
    [Consumes("application/x-www-form-urlencoded")]
    [RequestSizeLimit(FormBytes)]
    [RequestFormLimits(ValueCountLimit = 8, KeyLengthLimit = 64, ValueLengthLimit = 4096)]
    [EndpointSummary("Send a six-digit code to open the account page without a password.")]
    [EndpointDescription("Posted by the page with login and the anti-forgery field. It is the code of a forgotten password, by email or WhatsApp, with the same limits. The answer is the same whether or not an account has the address or number.")]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest, "text/html")]
    [ProducesResponseType(typeof(string), StatusCodes.Status429TooManyRequests, "text/html")]
    [ProducesResponseType(typeof(string), StatusCodes.Status503ServiceUnavailable, "text/html")]
    public async Task<IActionResult> SendAccountCodeAsync([FromForm] ProveAccountForm form,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);
        if (!await Antiforgery.IsRequestValidAsync(HttpContext))
        {
            return PageExpired();
        }

        return await sendAccountCodeHandler.HandleAsync(form.Login, cancellationToken) switch
        {
            StartPasswordResetResult.Accepted accepted => Code(accepted.ResetId, accepted.MaskedDestination,
                message: null),
            StartPasswordResetResult.RateLimited limited => Limited(limited.RetryAfter),
            StartPasswordResetResult.DeliveryUnavailable => Start(StatusCodes.Status503ServiceUnavailable,
                "We can't send codes to phone numbers right now. Try again later."),
            StartPasswordResetResult.Invalid => Start(StatusCodes.Status400BadRequest,
                "Enter an email address, or a phone number with its country code."),
            _ => throw new InvalidOperationException("Unexpected code request outcome.")
        };
    }

    /// <summary>Opens the account after the code.</summary>
    [HttpPost("code/check", Name = "VerifyAccountCode")]
    [SharedRateLimit(nameof(RateLimits.SharedPasswordResetVerifiesPerAddress))]
    [Consumes("application/x-www-form-urlencoded")]
    [RequestSizeLimit(FormBytes)]
    [RequestFormLimits(ValueCountLimit = 8, KeyLengthLimit = 64, ValueLengthLimit = 4096)]
    [EndpointSummary("Open the account page with a code.")]
    [EndpointDescription("Posted by the page with request, code and the anti-forgery field. A code works once, for 10 minutes and for five guesses. It opens the page and cannot set a password afterwards.")]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest, "text/html")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> VerifyAccountCodeAsync([FromForm] AccountCodeForm form,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);
        if (!await Antiforgery.IsRequestValidAsync(HttpContext))
        {
            return PageExpired();
        }

        return await verifyAccountCodeHandler.HandleAsync(form.CodeId, form.Code, cancellationToken) switch
        {
            AccountPageResult.CodeRejected => Code(form.CodeId, contact: null,
                "That code is wrong or expired. Check it, or go back and ask for a new one."),
            var result => Show(result)
        };
    }

    /// <summary>Asks for the deletion of the account.</summary>
    [HttpPost("deletion", Name = "DeleteAccountOnPage")]
    [Consumes("application/x-www-form-urlencoded")]
    [RequestSizeLimit(FormBytes)]
    [RequestFormLimits(ValueCountLimit = 8, KeyLengthLimit = 64, ValueLengthLimit = 4096)]
    [EndpointSummary("Delete the account from the web page.")]
    [EndpointDescription("Posted by the open page with its single-use visit, confirm=yes and the anti-forgery field. Every device is signed out, and the account is deleted after 30 days, as from the app. Suspended, banned and deactivated people can use it too. A suspension or ban stays with the account until then.")]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest, "text/html")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> DeleteAccountOnPageAsync([FromForm] AccountStepForm form,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);
        return await Antiforgery.IsRequestValidAsync(HttpContext)
            ? Show(await deleteAccountOnPageHandler.HandleAsync(form.Visit,
                string.Equals(form.Confirm, "yes", StringComparison.Ordinal), cancellationToken))
            : PageExpired();
    }

    /// <summary>Keeps an account that was going to be deleted.</summary>
    [HttpPost("deletion/cancellation", Name = "KeepAccountOnPage")]
    [Consumes("application/x-www-form-urlencoded")]
    [RequestSizeLimit(FormBytes)]
    [RequestFormLimits(ValueCountLimit = 8, KeyLengthLimit = 64, ValueLengthLimit = 4096)]
    [EndpointSummary("Cancel the deletion of the account from the web page.")]
    [EndpointDescription("Posted by the open page with its single-use visit and the anti-forgery field. The account is as before: a suspension or ban that was in force still is. Nobody is signed in.")]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest, "text/html")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> KeepAccountOnPageAsync([FromForm] AccountStepForm form,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);
        return await Antiforgery.IsRequestValidAsync(HttpContext)
            ? Show(await keepAccountOnPageHandler.HandleAsync(form.Visit, cancellationToken))
            : PageExpired();
    }

    /// <summary>Sends an appeal.</summary>
    [HttpPost("appeal", Name = "SendAppeal")]
    [Consumes("application/x-www-form-urlencoded")]
    [RequestSizeLimit(FormBytes)]
    [RequestFormLimits(ValueCountLimit = 8, KeyLengthLimit = 64, ValueLengthLimit = 4096)]
    [EndpointSummary("Ask the team to look at a suspension or ban again.")]
    [EndpointDescription("Posted by the open page with its single-use visit, text of up to 1,000 characters and the anti-forgery field. There is one appeal for each suspension or ban. The page shows the answer later, and an account with an email address gets it by email too.")]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest, "text/html")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> SendAppealAsync([FromForm] AccountStepForm form,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(form);
        return await Antiforgery.IsRequestValidAsync(HttpContext)
            ? Show(await sendAppealHandler.HandleAsync(form.Visit, form.Text, cancellationToken))
            : PageExpired();
    }

    private ContentResult Show(AccountPageResult result) => result switch
    {
        AccountPageResult.Opened opened => Account(StatusCodes.Status200OK, opened.Visit, message: null),
        AccountPageResult.NotConfirmed again => Account(StatusCodes.Status400BadRequest, again.Visit,
            "Tick the box to delete your account."),
        AccountPageResult.UnusableAppeal again => Account(StatusCodes.Status400BadRequest, again.Visit,
            "Write a message of at most 1,000 characters."),
        AccountPageResult.AppealSent sent => Account(StatusCodes.Status200OK, sent.Visit, "We got your message."),
        AccountPageResult.NotProven => Start(StatusCodes.Status200OK,
            "We found no account with these details. Check them and try again."),
        AccountPageResult.Expired => Start(StatusCodes.Status400BadRequest,
            "This page expired. Show us again that the account is yours."),
        AccountPageResult.Limited limited => Limited(limited.RetryAfter),
        AccountPageResult.DeletionScheduled deletion => Notice("Your account will be deleted",
            $"Every device is signed out. The account is deleted on {SignInPageView.Date(deletion.DeletesAt)}. To change your mind, come back to this page before then."),
        AccountPageResult.Kept { Restricted: true } => Notice("Your account is kept",
            "It will not be deleted. The suspension or ban is still in force."),
        AccountPageResult.Kept => Notice("Your account is kept", "It will not be deleted. Open the WeCan app to sign in."),
        _ => throw new InvalidOperationException("Unexpected account page outcome.")
    };

    private ContentResult PageExpired() => Start(StatusCodes.Status400BadRequest,
        "This page expired. Show us again that the account is yours.");

    private ContentResult Limited(TimeSpan wait)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling(wait.TotalSeconds));
        Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        return Start(StatusCodes.Status429TooManyRequests,
            $"Too many attempts. Wait {(seconds + 59) / 60} minutes, then try again.");
    }

    private ContentResult Start(int status, string? message)
    {
        var (field, token) = Tokens();
        return Html(status, AccountPageView.RenderStart(PagePath, field, token, message, availability.Google,
            availability.Apple));
    }

    private ContentResult Code(Guid codeId, string? contact, string? message)
    {
        var (field, token) = Tokens();
        return Html(message is null ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest,
            AccountPageView.RenderCode(PagePath, field, token, codeId, contact, message));
    }

    private ContentResult Account(int status, AccountPageVisit visit, string? message)
    {
        var (field, token) = Tokens();
        return Html(status, AccountPageView.Render(PagePath, field, token, visit, message));
    }

    private ContentResult Notice(string title, string text) =>
        Html(StatusCodes.Status200OK, SignInPageView.RenderNotice(title, text));

    private (string Field, string Token) Tokens()
    {
        var tokens = Antiforgery.GetAndStoreTokens(HttpContext);
        return (tokens.FormFieldName, tokens.RequestToken!);
    }

    // Private, never cached or framed, and never sent on as a referrer, like the sign-in page.
    private ContentResult Html(int status, string content)
    {
        var headers = Response.Headers;
        headers.CacheControl = "no-store";
        headers.Pragma = "no-cache";
        headers.ContentSecurityPolicy = SignInPageView.ContentSecurityPolicy;
        headers.XFrameOptions = "DENY";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";
        return new ContentResult { StatusCode = status, ContentType = "text/html; charset=utf-8", Content = content };
    }
}
