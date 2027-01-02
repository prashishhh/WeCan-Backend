using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Users.RequestAccountDeletion;
using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Application.Features.Users.RequestAccountDeletion;

namespace WeCan.Api.Features.Users.RequestAccountDeletion;

/// <summary>Deletes the caller's own account from the app, as App Store guideline 5.1.1(v) requires.</summary>
/// <remarks>
/// Only a WeCan access token with the <c>account:delete</c> scope reaches this operation, and only for its own account.
/// The deletion completes after 30 days; until then the holder can sign in and choose to keep the account on the
/// sign-in page. With the token server off the route answers 404.
/// </remarks>
[ApiController]
[Route("api/v1/account/deletion")]
[Authorize(Policy = Policies.DeleteOwnAccount)]
[RequiresTokenServer]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class AccountDeletionController(RequestAccountDeletionHandler requestAccountDeletionHandler)
    : ControllerBase
{
    [HttpPost(Name = "RequestAccountDeletion")]
    [EndpointSummary("Delete your account. Requires account:delete.")]
    [EndpointDescription("Schedules the deletion of the caller's account for 30 days from now and signs out every device, this one included, at once. The device making the request must have signed in or been confirmed within the last 10 minutes, or the answer is 403 recent_sign_in_required and the app confirms the person first (POST /api/v1/sessions/current/confirmation). Until deletesAt the person can sign in and choose to keep the account on the sign-in page; signing in alone does not cancel. Then the profile, contacts, credentials and links are removed, the email address and phone number become free for a new sign-up, and the username stays unavailable for 90 more days. appleAccess tells whether WeCan's access to a linked Apple ID was revoked with Apple (revoked), could not be (not_revoked: the app shows how to stop using Sign in with Apple in the Apple ID settings) or no Apple ID is linked (null). The account's email gets a notice with the date. An inactive account gets 403.")]
    [ProducesResponseType<AccountDeletionResponse>(StatusCodes.Status202Accepted, "application/json")]
    public async Task<IActionResult> RequestAccountDeletionAsync(CancellationToken cancellationToken) =>
        await requestAccountDeletionHandler.HandleAsync(cancellationToken) switch
        {
            RequestAccountDeletionResult.Scheduled scheduled => Accepted(new AccountDeletionResponse(
                scheduled.DeletesAt, scheduled.Apple switch
                {
                    AppleRevocation.Revoked => "revoked",
                    AppleRevocation.NotRevoked => "not_revoked",
                    _ => null
                })),
            RequestAccountDeletionResult.RecentSignInRequired => CodedProblem(StatusCodes.Status403Forbidden,
                "recent_sign_in_required"),
            RequestAccountDeletionResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected deletion outcome.")
        };

    private ObjectResult CodedProblem(int status, string code)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status);
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
