using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Users.DeactivateAccount;

namespace WeCan.Api.Features.Users.DeactivateAccount;

/// <summary>Deactivating the caller's own account from the app's settings.</summary>
/// <remarks>
/// Only the account's own WeCan access token with the <c>account:deactivate</c> scope reaches the route, and only
/// from a device that signed in or was confirmed within the last ten minutes. Reactivation happens on the
/// sign-in page, never here, because a deactivated account has no signed-in device.
/// </remarks>
[ApiController]
[Route("api/v1/account/deactivation")]
[Authorize(Policy = Policies.DeactivateOwnAccount)]
[RequiresTokenServer]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class AccountDeactivationController(DeactivateAccountHandler deactivateAccountHandler)
    : ControllerBase
{
    /// <summary>Deactivates the caller's account and signs out every device.</summary>
    [HttpPost(Name = "DeactivateAccount")]
    [EndpointSummary("Deactivate your account. Requires account:deactivate.")]
    [EndpointDescription("Hides the caller's account and signs out every device, this one included, at once. Nothing is removed: the username, contacts, sign-in methods and profile stay. The device making the request must have signed in or been confirmed within the last 10 minutes, or the answer is 403 recent_sign_in_required and the app confirms the person first (POST /api/v1/sessions/current/confirmation). To use the account again the person signs in and chooses Reactivate my account on the sign-in page; signing in alone does not reactivate it. The account's email gets a notice. An inactive account gets 403.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeactivateAccountAsync(CancellationToken cancellationToken) =>
        await deactivateAccountHandler.HandleAsync(cancellationToken) switch
        {
            DeactivateAccountResult.Deactivated => NoContent(),
            DeactivateAccountResult.RecentSignInRequired => CodedProblem(StatusCodes.Status403Forbidden,
                "recent_sign_in_required"),
            DeactivateAccountResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected deactivation outcome.")
        };

    private ObjectResult CodedProblem(int status, string code)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status);
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
