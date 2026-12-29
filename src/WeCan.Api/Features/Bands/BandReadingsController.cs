using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Bands.GetBandDay;
using WeCan.Api.Features.Bands.SaveBandReadings;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Bands.GetBandDay;
using WeCan.Application.Features.Bands.SaveBandReadings;

namespace WeCan.Api.Features.Bands;

/// <summary>The readings of the caller's fitness band.</summary>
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
public sealed class BandReadingsController(SaveBandReadingsHandler saveBandReadingsHandler,
    GetBandDayHandler getBandDayHandler) : ControllerBase
{
    /// <summary>Saves readings.</summary>
    [HttpPost("readings", Name = "SaveBandReadings")]
    [Consumes("application/json")]
    [RequestSizeLimit(512 * 1024)]
    [EndpointSummary("Save what your band recorded. Requires band:use.")]
    [EndpointDescription("Send everything the band still has, as often as wanted: a reading that is sent again is never counted twice. steps are quarters of an hour that start at :00, :15, :30 or :45, with calories in kilocalories. heartRates are kept once a minute. Times need an offset, such as 2026-12-28T06:15:00+05:45. At most 2,500 of each kind; send more in another request. Readings that cannot be true are left out and counted in ignored: a heart rate of 0, a time in the future, older than 31 days or before the band was connected. 409 band_not_connected means the pairing is not the connected one, so stop copying and read the band again. A missing or unreadable time or value returns 400 invalid_input with field, and nothing is saved.")]
    [ProducesResponseType<SaveBandReadingsResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SaveBandReadingsAsync(SaveBandReadingsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await saveBandReadingsHandler.HandleAsync(request.Command(), cancellationToken),
            saved => Ok(new SaveBandReadingsResponse(saved.Saved, saved.Ignored, saved.LastSavedAt)));
    }

    /// <summary>Shows one day.</summary>
    [HttpGet("days/{date}", Name = "GetBandDay")]
    [EndpointSummary("Show the steps and heart rate of one day. Requires band:use.")]
    [EndpointDescription("date is yyyy-MM-dd and timeZone a name such as Asia/Kathmandu; together they say when the day begins and ends. A day without readings has a total of 0 and heartRate null. It also works while no band is connected, for what was saved before. A wrong value returns 400 invalid_input with field.")]
    [ProducesResponseType<BandDayResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> GetBandDayAsync(string date, [FromQuery] string? timeZone,
        CancellationToken cancellationToken) =>
        this.Answer(await getBandDayHandler.HandleAsync(new GetBandDayQuery(date, timeZone), cancellationToken),
            day => Ok(BandDayResponse.Of(date, timeZone!, day)));
}
