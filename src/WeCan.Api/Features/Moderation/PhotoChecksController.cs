using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.ApprovePhoto;
using WeCan.Api.Features.Moderation.GetPhotoCheck;
using WeCan.Api.Features.Moderation.RefusePhoto;
using WeCan.Api.Features.Moderation.RemovePhoto;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.ApprovePhoto;
using WeCan.Application.Features.Moderation.GetPhotoCheck;
using WeCan.Application.Features.Moderation.RefusePhoto;
using WeCan.Application.Features.Moderation.RemovePhoto;

namespace WeCan.Api.Features.Moderation;

/// <summary>The check of every photo before others see it, and the removal of one that broke a rule.</summary>
[ApiController]
[Route("api/v1/staff/photos/{photoId:guid}")]
[RequiresTokenServer]
[Authorize(Policy = Policies.WorkAsStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class PhotoChecksController(GetPhotoCheckHandler getPhotoCheckHandler,
    ApprovePhotoHandler approvePhotoHandler, RefusePhotoHandler refusePhotoHandler,
    RemovePhotoHandler removePhotoHandler) : ControllerBase
{
    /// <summary>Opens a photo to check.</summary>
    [HttpGet(Name = "GetPhotoCheck")]
    [EndpointSummary("Staff: open a photo that waits for its check.")]
    [EndpointDescription("Shows the person's other photos beside it, to compare the face. purpose says whether it is a profile photo or a cover, and cover names the event or community. Returns 404 not_found for a photo that was refused or taken away, and for one that only somebody else on the team may check.")]
    [ProducesResponseType<PhotoCheckResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetPhotoCheckAsync(Guid photoId, CancellationToken cancellationToken) =>
        await getPhotoCheckHandler.HandleAsync(photoId, cancellationToken) switch
        {
            GetPhotoCheckResult.Found found => Ok(PhotoCheckResponse.From(found)),
            GetPhotoCheckResult.NotFound =>
                DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            GetPhotoCheckResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected photo check outcome.")
        };

    /// <summary>Lets others see the photo.</summary>
    [HttpPost("approval", Name = "ApprovePhoto")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: approve a waiting photo.")]
    [EndpointDescription("showsFace says whether it shows the person's own face; the first photo of a profile has to, and a cover does not: send false. An earlier cover is taken away. A photo that it replaces is taken away. The person gets a notification. Returns 409 main_photo_needs_face when it would replace the only photo with a face: refuse it instead. Returns 400 invalid_input without showsFace, and 404 not_found for a photo that does not wait any more.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ApprovePhotoAsync(Guid photoId, ApprovePhotoRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this,
            await approvePhotoHandler.HandleAsync(photoId, request.ShowsFace, cancellationToken));
    }

    /// <summary>Refuses the photo.</summary>
    [HttpPost("refusal", Name = "RefusePhoto")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: refuse a waiting photo.")]
    [EndpointDescription("Nobody else ever sees it. The person gets a notification and reads the refusal beside the photo: not_yourself, unclear, objectionable or contact_details. not_yourself is for profile photos only. For a picture that is illegal or very serious, open the account afterwards and suspend it. Returns 400 invalid_input for another code, and 404 not_found for a photo that does not wait any more.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> RefusePhotoAsync(Guid photoId, RefusePhotoRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this,
            await refusePhotoHandler.HandleAsync(photoId, request.Refusal, cancellationToken));
    }

    /// <summary>Takes an approved photo away.</summary>
    [HttpPost("removal", Name = "RemovePhoto")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: take an approved photo away.")]
    [EndpointDescription("The rest of the profile stays, but it is hidden when no approved photo with a face is left. caseId closes a report about this person, or about the event or community of a cover, with it. The person gets a notification with the broken rule, never who reported it. Returns 400 invalid_input with the field, and 404 not_found for a photo that others do not see.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> RemovePhotoAsync(Guid photoId, RemovePhotoRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return DecisionProblems.Answer(this, await removePhotoHandler.HandleAsync(photoId, request.CaseId,
            request.Rule, request.Reason, cancellationToken));
    }
}
