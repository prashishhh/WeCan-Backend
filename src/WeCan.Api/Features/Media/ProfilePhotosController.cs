using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Media.AddProfilePhoto;
using WeCan.Api.Features.Media.OrderProfilePhotos;
using WeCan.Application.Features.Media.AddProfilePhoto;
using WeCan.Application.Features.Media.ListProfilePhotos;
using WeCan.Application.Features.Media.OrderProfilePhotos;
using WeCan.Application.Features.Media.ProfilePhotos;
using WeCan.Application.Features.Media.RemoveProfilePhoto;

namespace WeCan.Api.Features.Media;

/// <summary>The photos of the caller's own Discovery profile.</summary>
/// <remarks>
/// Staff look at every photo before others see it (decision C7). Every route answers with all photos as they are
/// afterwards, so the app never has to work out what a change did to the others.
/// </remarks>
[ApiController]
[Route("api/v1/discovery/profile/photos")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProfilePhotosResponse>(StatusCodes.Status200OK, "application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class ProfilePhotosController(ListProfilePhotosHandler listProfilePhotosHandler,
    AddProfilePhotoHandler addProfilePhotoHandler, OrderProfilePhotosHandler orderProfilePhotosHandler,
    RemoveProfilePhotoHandler removeProfilePhotoHandler) : ControllerBase
{
    /// <summary>Lists the caller's photos.</summary>
    [HttpGet(Name = "ListProfilePhotos")]
    [EndpointSummary("List your own photos. Requires discovery:use.")]
    [EndpointDescription("Also shows photos that wait for their check, and those refused in the last 30 days with the reason. The addresses in links work for about an hour.")]
    public async Task<IActionResult> ListProfilePhotosAsync(CancellationToken cancellationToken) =>
        Answer(await listProfilePhotosHandler.HandleAsync(cancellationToken));

    /// <summary>Adds a photo.</summary>
    [HttpPost(Name = "AddProfilePhoto")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(AddProfilePhotoRequest.MaxBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = AddProfilePhotoRequest.MaxBytes)]
    [EndpointSummary("Add a photo to your profile. Requires discovery:use.")]
    [EndpointDescription("Send a JPEG, PNG or WebP of at most 10 MB and at least 400 pixels a side; an iPhone's HEIC has to be converted first. The picture is stored anew without its location and camera details, and waits for staff before others see it. replaces: a photo whose place it takes; an approved one stays visible until the new one is approved. Returns 400 photo_not_readable or photo_too_small, 413 photo_too_large, 404 not_found for an unknown replaces, 409 limit_reached when there are four photos, 429 rate_limited after 20 uploads in a day, and 503 photos_unavailable.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> AddProfilePhotoAsync([FromForm] AddProfilePhotoRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.File is null)
        {
            return DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "photo_not_readable");
        }

        return Answer(await addProfilePhotoHandler.HandleAsync(new FormPhoto(request.File), request.Replaces,
            cancellationToken));
    }

    /// <summary>Puts the photos in a new order.</summary>
    [HttpPut("order", Name = "OrderProfilePhotos")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Change the order of your photos. Requires discovery:use.")]
    [EndpointDescription("photoIds: every waiting or approved photo that has a place, each exactly once; leave out one that waits to replace another. Returns 400 invalid_input when the list does not match, so load the photos again, and 409 first_photo_needs_face when the first approved one does not show your face.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> OrderProfilePhotosAsync(OrderProfilePhotosRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Answer(await orderProfilePhotosHandler.HandleAsync(request.PhotoIds, cancellationToken));
    }

    /// <summary>Takes a photo away.</summary>
    [HttpDelete("{photoId:guid}", Name = "RemoveProfilePhoto")]
    [EndpointSummary("Remove one of your photos. Requires discovery:use.")]
    [EndpointDescription("Works for a photo in any state. A visible profile is hidden when no approved photo with your face is left, so ask before removing the last one. Returns 404 not_found for a photo that is not yours.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> RemoveProfilePhotoAsync(Guid photoId, CancellationToken cancellationToken) =>
        Answer(await removeProfilePhotoHandler.HandleAsync(photoId, cancellationToken));

    private IActionResult Answer(ProfilePhotosResult result) => result switch
    {
        ProfilePhotosResult.Listed listed => Ok(ProfilePhotosResponse.From(listed.Photos)),
        ProfilePhotosResult.NotReadable => Problem(StatusCodes.Status400BadRequest, "photo_not_readable"),
        ProfilePhotosResult.TooSmall => Problem(StatusCodes.Status400BadRequest, "photo_too_small"),
        ProfilePhotosResult.TooLarge => Problem(StatusCodes.Status413PayloadTooLarge, "photo_too_large"),
        ProfilePhotosResult.InvalidOrder => Problem(StatusCodes.Status400BadRequest, "invalid_input"),
        ProfilePhotosResult.NotFound => Problem(StatusCodes.Status404NotFound, "not_found"),
        ProfilePhotosResult.Full => Problem(StatusCodes.Status409Conflict, "limit_reached"),
        ProfilePhotosResult.FaceFirst => Problem(StatusCodes.Status409Conflict, "first_photo_needs_face"),
        ProfilePhotosResult.LimitReached limit => DiscoveryProblems.LimitReached(this, limit.RetryAfter),
        ProfilePhotosResult.StorageUnavailable =>
            Problem(StatusCodes.Status503ServiceUnavailable, "photos_unavailable"),
        ProfilePhotosResult.NotEligible => DiscoveryProblems.NotAvailable(this),
        ProfilePhotosResult.Forbidden => Forbid(),
        _ => throw new InvalidOperationException("Unexpected photo outcome.")
    };

    private ObjectResult Problem(int status, string code) => DiscoveryProblems.Coded(this, status, code);
}
