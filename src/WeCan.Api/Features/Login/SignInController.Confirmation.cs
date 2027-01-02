using System.Globalization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using WeCan.Api.Features.Login.SignIn;
using WeCan.Application.Features.Login.ConfirmSession;
using WeCan.Application.Features.Login.GetSignInPage;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace WeCan.Api.Features.Login;

/// <summary>
/// The sign-in page in its second use: the app opened it with <c>session_confirmation</c> to confirm who is using a
/// device that is already signed in.
/// </summary>
/// <remarks>
/// A request with that parameter never signs anybody in, whatever its value: it ends with a <c>confirmation_code</c>,
/// with an error for the app, or on this page. It issues no authorization code and ignores an offer to link a provider.
/// </remarks>
public sealed partial class SignInController
{
    // The parameter that asks for a confirmation, and the one that returns its code to the app.
    private const string SessionConfirmationParameter = "session_confirmation";
    private const string ConfirmationCodeParameter = "confirmation_code";

    private static bool IsConfirmation(OpenIddictRequest request) =>
        request.HasParameter(SessionConfirmationParameter);

    /// <summary>Opens the page, goes straight to the chosen provider, or finishes the return from one.</summary>
    private async Task<IActionResult> OpenConfirmationAsync(IAntiforgery antiforgery, OpenIddictRequest request,
        string? ticket, CancellationToken cancellationToken)
    {
        var result = await ConfirmAsync(request, ticket is null ? null : new ConfirmationProof.Provider(ticket,
            ExternalSignInCookie.Binding(ExternalSignInCookie.PathAndQuery(Request))), cancellationToken);
        if (result is ConfirmSessionResult.Open && ChosenProvider() is { } providerName)
        {
            return ProviderChallenge(antiforgery, request, providerName);
        }

        var page = await getSignInPageHandler.HandleAsync(new GetSignInPageQuery(request.LoginHint),
            cancellationToken);
        return ConfirmationAnswer(result, antiforgery, request, page.Login,
            "That account isn't linked to the WeCan account on this device. Use the one you sign in with.");
    }

    /// <summary>Checks the posted password, leaves for the chosen provider, or returns to the app on Cancel.</summary>
    private async Task<IActionResult> PostConfirmationAsync(SignInForm form, IAntiforgery antiforgery,
        OpenIddictRequest request, string? login, CancellationToken cancellationToken)
    {
        if (string.Equals(form.Action, "cancel", StringComparison.Ordinal))
        {
            return Cancelled();
        }

        if (form.Provider is not null)
        {
            var opened = await ConfirmAsync(request, proof: null, cancellationToken);
            return opened is ConfirmSessionResult.Open && ConfiguredProvider(form.Provider) is { } providerName
                ? ProviderChallenge(antiforgery, request, providerName)
                : ConfirmationAnswer(opened, antiforgery, request, login: null, otherAccount: null);
        }

        var result = await ConfirmAsync(request, new ConfirmationProof.Password(form.Login, form.Password,
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown"), cancellationToken);
        return ConfirmationAnswer(result, antiforgery, request, login,
            "That's a different WeCan account. Use the account you're signed in to on this device.");
    }

    // A repeated parameter names no confirmation, so it is answered like an expired one.
    private Task<ConfirmSessionResult> ConfirmAsync(OpenIddictRequest request, ConfirmationProof? proof,
        CancellationToken cancellationToken) =>
        confirmSessionHandler.HandleAsync(new ConfirmSessionCommand(
            (StringValues)request.GetParameter(SessionConfirmationParameter).GetValueOrDefault() is [{ } value]
                ? value : null, request.CodeChallenge, proof), cancellationToken);

    private IActionResult ConfirmationAnswer(ConfirmSessionResult result, IAntiforgery antiforgery,
        OpenIddictRequest request, string? login, string? otherAccount)
    {
        switch (result)
        {
            case ConfirmSessionResult.Confirmed confirmed:
                return ConfirmationHandOff(request, confirmed.Code);
            case ConfirmSessionResult.Expired:
                return ConfirmationExpired();
            case ConfirmSessionResult.Open:
                return ConfirmationPage(antiforgery, request, StatusCodes.Status200OK, login, message: null);
            case ConfirmSessionResult.InvalidCredentials:
                return ConfirmationPage(antiforgery, request, StatusCodes.Status200OK, login, MismatchMessage);
            case ConfirmSessionResult.OtherAccount:
                return ConfirmationPage(antiforgery, request, StatusCodes.Status200OK, login: null, otherAccount);
            case ConfirmSessionResult.Limited limited:
                return ConfirmationPage(antiforgery, request, StatusCodes.Status429TooManyRequests, login,
                    LimitedMessage(limited.RetryAfter));
            default:
                throw new InvalidOperationException("Unexpected confirmation result.");
        }
    }

    /// <summary>
    /// Returns the person to the app with the one-time code and the request's state, at the request's registered
    /// return address, already checked by the token server.
    /// </summary>
    private RedirectResult ConfirmationHandOff(OpenIddictRequest request, string code)
    {
        var parameters = new Dictionary<string, string?> { [ConfirmationCodeParameter] = code };
        if (request.State is { } state)
        {
            parameters[Parameters.State] = state;
        }

        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        return Redirect(QueryHelpers.AddQueryString(request.RedirectUri!, parameters));
    }

    /// <summary>
    /// Returns <c>invalid_request</c> to the app, which starts a new confirmation. Nothing typed could make this one
    /// work, so the page is not shown.
    /// </summary>
    private ForbidResult ConfirmationExpired() => Forbid(new AuthenticationProperties(new Dictionary<string, string?>
    {
        [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidRequest,
        [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] =
            "The confirmation expired or was already used."
    }), OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

    private ContentResult ConfirmationPage(IAntiforgery antiforgery, OpenIddictRequest request, int status,
        string? login, string? message)
    {
        var (fieldName, token, hidden) = Prepare(antiforgery, request);
        return Html(status, SignInPageView.RenderConfirmation(Request.PathBase + Request.Path, hidden, fieldName,
            token, login, message, availability.Google, availability.Apple));
    }

    private string LimitedMessage(TimeSpan retryAfter)
    {
        var seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
        Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        return $"Too many sign-in attempts. Wait {Math.Max(1, (seconds + 59) / 60)} minutes, then try again.";
    }
}
