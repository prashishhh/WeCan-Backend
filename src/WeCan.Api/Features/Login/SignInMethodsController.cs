using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WeCan.Api.Common;
using WeCan.Api.Features.Login.AddPassword;
using WeCan.Api.Features.Login.ListSignInMethods;
using WeCan.Application.Features.Login.AddPassword;
using WeCan.Application.Features.Login.ListSignInMethods;
using WeCan.Application.Features.Login.UnlinkSignInMethod;
using WeCan.Application.Features.Registration.CompleteRegistration;

namespace WeCan.Api.Features.Login;

/// <summary>
/// The ways the caller's own account signs in: see its password and linked providers, remove a Google or Apple
/// link, and add a first password to an account made with Google or Apple.
/// </summary>
/// <remarks>
/// Only a WeCan access token with the <c>sign-in-methods:manage</c> scope reaches these operations, and only for its
/// own account. Links are added on the sign-in page, after the account's password, never here. Removing one needs a
/// session that signed in or was confirmed within the last ten minutes, and never removes the account's last
/// way to sign in. With the token server off the routes answer 404.
/// </remarks>
[ApiController]
[Route("api/v1/account/sign-in-methods")]
[Authorize(Policy = Policies.ManageOwnSignInMethods)]
[RequiresTokenServer]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class SignInMethodsController(ListSignInMethodsHandler list, UnlinkSignInMethodHandler unlink,
    AddPasswordHandler addPassword) : ControllerBase
{
    [HttpGet(Name = "ListSignInMethods")]
    [EndpointSummary("List how your account signs in. Requires sign-in-methods:manage.")]
    [EndpointDescription("Returns whether the caller's account has a password and which providers are linked to it, google and apple, in that order. Provider identifiers and addresses are never returned. Requires a WeCan access token; an external provider's token or an inactive account gets 403.")]
    [ProducesResponseType<SignInMethodsResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<ActionResult<SignInMethodsResponse>> ListSignInMethodsAsync(
        CancellationToken cancellationToken) =>
        await list.HandleAsync(cancellationToken) switch
        {
            ListSignInMethodsResult.Found found => Ok(new SignInMethodsResponse(found.HasPassword, found.Providers)),
            ListSignInMethodsResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected list outcome.")
        };

    [HttpDelete("{provider:maxlength(16)}", Name = "UnlinkSignInMethod")]
    [EndpointSummary("Remove Google or Apple from your account. Requires sign-in-methods:manage.")]
    [EndpointDescription("Removes the link to provider (google or apple) from the caller's account. The device making the request must have signed in or been confirmed within the last 10 minutes, or the answer is 403 recent_sign_in_required and the app confirms the person first (POST /api/v1/sessions/current/confirmation). The account's last way to sign in is never removed: 409 last_sign_in_method. A provider that is not linked, or any other name, returns 404. Devices stay signed in, and the account's email gets a notice.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> UnlinkSignInMethodAsync(string provider, CancellationToken cancellationToken) =>
        await unlink.HandleAsync(provider, cancellationToken) switch
        {
            UnlinkSignInMethodResult.Unlinked => NoContent(),
            UnlinkSignInMethodResult.NotLinked => NotFound(),
            UnlinkSignInMethodResult.LastMethod => CodedProblem(StatusCodes.Status409Conflict, "last_sign_in_method"),
            UnlinkSignInMethodResult.RecentSignInRequired => CodedProblem(StatusCodes.Status403Forbidden,
                "recent_sign_in_required"),
            UnlinkSignInMethodResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected unlink outcome.")
        };

    [HttpPost("password", Name = "AddPassword")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Add a password to an account made with Google or Apple. Requires sign-in-methods:manage.")]
    [EndpointDescription("Adds a first password, so the account can also sign in with its email address or phone number, and can then remove Google or Apple. Same rules as sign-up: 15–128 characters, not on the blocked-password list (400 password_too_short, password_too_long or password_blocked). The device making the request must have signed in or been confirmed within the last 10 minutes (403 recent_sign_in_required). An account that already has a password gets 409 password_already_set and changes it with Forgot password instead; one with no email address or phone number to sign in with gets 409 sign_in_contact_required. Devices stay signed in, and the account's email gets a notice.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> AddPasswordAsync(AddPasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await addPassword.HandleAsync(request.Password, cancellationToken) switch
        {
            AddPasswordResult.Added => NoContent(),
            AddPasswordResult.Rejected rejected => CodedProblem(StatusCodes.Status400BadRequest,
                rejected.Problem switch
                {
                    PasswordProblem.TooShort => "password_too_short",
                    PasswordProblem.TooLong => "password_too_long",
                    PasswordProblem.Blocked => "password_blocked",
                    _ => "invalid_input"
                }),
            AddPasswordResult.RecentSignInRequired => CodedProblem(StatusCodes.Status403Forbidden,
                "recent_sign_in_required"),
            AddPasswordResult.AlreadySet => CodedProblem(StatusCodes.Status409Conflict, "password_already_set"),
            AddPasswordResult.NoSignInContact => CodedProblem(StatusCodes.Status409Conflict,
                "sign_in_contact_required"),
            AddPasswordResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected password addition outcome.")
        };
    }

    private ObjectResult CodedProblem(int status, string code)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status);
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
