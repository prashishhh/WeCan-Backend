using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Media.OpenStoredPhoto;

namespace WeCan.Api.Features.Media;

/// <summary>Serves photos while development keeps them in a folder. In production Cloudflare serves them.</summary>
/// <remarks>
/// Anonymous, because a picture view sends no token: the signature in the address, which ends within the hour, is the
/// permission. Without the folder, as in production, every address answers 404.
/// </remarks>
[ApiController]
[Route("api/v1/media")]
[RequiresTokenServer]
[AllowAnonymous]
[EnableRateLimiting(RateLimits.Media)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StoredPhotosController(OpenStoredPhotoHandler openStoredPhotoHandler) : ControllerBase
{
    /// <summary>Opens a photo by its signed address.</summary>
    [HttpGet("{storageKey}/{size}", Name = "OpenStoredPhoto")]
    [EndpointSummary("Development only: open a photo by the address the API gave out.")]
    [EndpointDescription("Never build this address: use the links of a photo as they are. They point here only on a developer's computer and to Cloudflare everywhere else. Returns 404 for a wrong or expired signature.")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "image/jpeg")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<IActionResult> OpenStoredPhotoAsync(string storageKey, string size, [FromQuery] long expires,
        [FromQuery] string? signature, CancellationToken cancellationToken)
    {
        if (await openStoredPhotoHandler.HandleAsync(storageKey, size, expires, signature, cancellationToken)
            is not { } file)
        {
            return DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found");
        }

        Response.Headers.XContentTypeOptions = "nosniff";
        return File(file, "image/jpeg");
    }
}
