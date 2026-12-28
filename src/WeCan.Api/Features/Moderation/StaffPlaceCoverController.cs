using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Media;
using WeCan.Api.Features.Moderation.SetPlaceCover;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.RemovePlaceCover;
using WeCan.Application.Features.Moderation.SetPlaceCover;

namespace WeCan.Api.Features.Moderation;

/// <summary>The cover of a place. Only the team adds one, never a person of the app (decision C50).</summary>
[ApiController]
[Route("api/v1/staff/places/{placeId:guid}/cover")]
[RequiresTokenServer]
[Authorize(Policy = Policies.WorkAsStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType(StatusCodes.Status204NoContent)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class StaffPlaceCoverController(SetPlaceCoverHandler setPlaceCoverHandler,
    RemovePlaceCoverHandler removePlaceCoverHandler) : ControllerBase
{
    /// <summary>Adds or replaces a cover.</summary>
    [HttpPut(Name = "SetPlaceCover")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(CoverRequest.MaxBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = CoverRequest.MaxBytes)]
    [EndpointSummary("Staff: give a place a cover, or replace the one it has.")]
    [EndpointDescription("Only a photo that the team took or has the right to use, never one from Google Maps or another website without permission. Look at it first: nobody may be recognisable, and nobodyRecognisable true says so. Send a JPEG, PNG or WebP of at most 10 MB and at least 400 pixels a side. People see it at once while the place is listed. Returns 400 invalid_input with field, 400 photo_not_readable or photo_too_small, 413 photo_too_large, 404 not_found, 429 rate_limited after 100 uploads in a day, and 503 photos_unavailable.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> SetPlaceCoverAsync(Guid placeId, [FromForm] PlaceCoverRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.File is null)
        {
            return DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "photo_not_readable");
        }

        return await setPlaceCoverHandler.HandleAsync(placeId, request.ToInput(), new FormPhoto(request.File),
            cancellationToken) switch
        {
            SetPlaceCoverResult.Answered answered => DecisionProblems.Answer(this, answered.Reason),
            SetPlaceCoverResult.NotStored notStored => this.Answer(notStored.Reason),
            _ => throw new InvalidOperationException("Unexpected outcome.")
        };
    }

    /// <summary>Takes the cover away.</summary>
    [HttpDelete(Name = "RemovePlaceCover")]
    [EndpointSummary("Staff: remove the cover of a place.")]
    [EndpointDescription("The app shows the category instead. Open reports stay open. Repeating it changes nothing. Returns 404 not_found when there is no such place.")]
    public async Task<IActionResult> RemovePlaceCoverAsync(Guid placeId, CancellationToken cancellationToken) =>
        DecisionProblems.Answer(this, await removePlaceCoverHandler.HandleAsync(placeId, cancellationToken));
}
