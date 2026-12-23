using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WeCan.Api.Features.Login.ListSignInMethods;
using WeCan.Application.Features.Login.ListSignInMethods;
using WeCan.Application.Features.Login.UnlinkSignInMethod;

namespace WeCan.Api.Features.Login;

/// <summary>
/// The ways the caller's own account signs in: see its password and linked providers, and remove a Google or Apple
/// link.
/// </summary>
/// <remarks>
/// Only a WeCan access token with the <c>sign-in-methods:manage</c> scope reaches these operations, and only for its
/// own account. Links are added on the sign-in page, after the account's password, never here. Removing one needs a
/// session that signed in within the last ten minutes, and never removes the account's last way to sign in. With the
/// token server off the routes answer 404.
/// </remarks>
[ApiController]
[Route("api/v1/account/sign-in-methods")]
[Authorize(Policy = Policies.ManageOwnSignInMethods)]
[RequiresTokenServer]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class SignInMethodsController(ListSignInMethodsHandler list, UnlinkSignInMethodHandler unlink)
    : ControllerBase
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
    [EndpointDescription("Removes the link to provider (google or apple) from the caller's account. The device making the request must have signed in within the last 10 minutes, or the answer is 403 recent_sign_in_required and the app signs in again first. The account's last way to sign in is never removed: 409 last_sign_in_method. A provider that is not linked, or any other name, returns 404. Devices stay signed in, and the account's email gets a notice.")]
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

    private ObjectResult CodedProblem(int status, string code)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status);
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
