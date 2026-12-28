using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Bands.ChangeBandPermission;
using WeCan.Api.Features.Bands.ConnectBand;
using WeCan.Api.Features.Bands.GetBand;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Bands.ChangeBandPermission;
using WeCan.Application.Features.Bands.ConnectBand;
using WeCan.Application.Features.Bands.DeleteBandData;
using WeCan.Application.Features.Bands.DisconnectBand;
using WeCan.Application.Features.Bands.GetBand;

namespace WeCan.Api.Features.Bands;

/// <summary>The caller's fitness band: its permissions, its connection and the deletion of what it brought.</summary>
[ApiController]
[Route("api/v1/band")]
[RequiresTokenServer]
[RequiresBand]
[Authorize(Policy = Policies.UseBand)]
[EnableRateLimiting(RateLimits.Band)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class BandController(GetBandHandler getBandHandler,
    ChangeBandPermissionHandler changeBandPermissionHandler, ConnectBandHandler connectBandHandler,
    DisconnectBandHandler disconnectBandHandler, DeleteBandDataHandler deleteBandDataHandler) : ControllerBase
{
    /// <summary>Shows the permissions and the band.</summary>
    [HttpGet(Name = "GetBand")]
    [EndpointSummary("Show your band permissions and your band. Requires band:use.")]
    [EndpointDescription("permissions always holds both, health_data and band_collection, with the document to show for each. Neither is given until the person gives it. needsRenewal means a newer document was published. connection is null while no band is connected. All band routes return 404 while bands are switched off.")]
    [ProducesResponseType<BandResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetBandAsync(CancellationToken cancellationToken) =>
        this.Answer(await getBandHandler.HandleAsync(cancellationToken), state => Ok(BandResponse.Of(state)));

    /// <summary>Gives or withdraws one permission.</summary>
    [HttpPut("permissions/{type}", Name = "ChangeBandPermission")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Give or withdraw one band permission. Requires band:use.")]
    [EndpointDescription("type is health_data or band_collection. Ask for each on its own, with nothing chosen beforehand. To give it, send given true with the documentId the person accepted. 409 consent_outdated means a newer document was published: read the band again and show it. 503 consent_unavailable means none is published. Withdrawing always works, disconnects the band at once and keeps the readings, which the app then offers to delete.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> ChangeBandPermissionAsync(string type, ChangeBandPermissionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await changeBandPermissionHandler.HandleAsync(
            new ChangeBandPermissionCommand(type, request.Given, request.DocumentId), cancellationToken));
    }

    /// <summary>Connects a band.</summary>
    [HttpPut("connection", Name = "ConnectBand")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Connect your band. Requires band:use.")]
    [EndpointDescription("Send a new UUID as connectionId for each pairing, and the same one when repeating a request or after a firmware update. One band at a time: 409 band_already_connected means another pairing is connected, so disconnect it first. 409 permission_required means a permission is missing or needs renewal. A wrong value returns 400 invalid_input with field.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ConnectBandAsync(ConnectBandRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await connectBandHandler.HandleAsync(
            new ConnectBandCommand(request.ConnectionId, request.Model, request.FirmwareVersion), cancellationToken));
    }

    /// <summary>Disconnects the band.</summary>
    [HttpDelete("connection", Name = "DisconnectBand")]
    [EndpointSummary("Disconnect your band. Requires band:use.")]
    [EndpointDescription("Nothing more is saved from it. The permissions and the readings stay. Returns 204 also when no band is connected.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DisconnectBandAsync(CancellationToken cancellationToken) =>
        this.Answer(await disconnectBandHandler.HandleAsync(cancellationToken));

    /// <summary>Deletes everything about the band.</summary>
    [HttpDelete(Name = "DeleteBandData")]
    [EndpointSummary("Delete everything your band brought. Requires band:use.")]
    [EndpointDescription("Deletes the readings and the connection at once and withdraws both permissions. It cannot be undone, so the app asks first. Returns 204 also when there is nothing.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteBandDataAsync(CancellationToken cancellationToken) =>
        this.Answer(await deleteBandDataHandler.HandleAsync(cancellationToken));
}
