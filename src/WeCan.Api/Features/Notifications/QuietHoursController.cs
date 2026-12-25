using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Notifications.GetQuietHours;
using WeCan.Api.Features.Notifications.SaveQuietHours;
using WeCan.Application.Features.Notifications.GetQuietHours;
using WeCan.Application.Features.Notifications.SaveQuietHours;

namespace WeCan.Api.Features.Notifications;

/// <summary>The hours in which the caller's phones stay silent.</summary>
[ApiController]
[Route("api/v1/notifications/quiet-hours")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class QuietHoursController(GetQuietHoursHandler getQuietHoursHandler,
    SaveQuietHoursHandler saveQuietHoursHandler) : ControllerBase
{
    /// <summary>Shows the quiet hours.</summary>
    [HttpGet(Name = "GetQuietHours")]
    [EndpointSummary("Show when your phones stay silent. Requires discovery:use.")]
    [EndpointDescription("isOn is false until the person switches the hours on. Until something is saved, the times are the suggestion 22:00 to 07:00.")]
    [ProducesResponseType<QuietHoursResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetQuietHoursAsync(CancellationToken cancellationToken) =>
        this.Answer(await getQuietHoursHandler.HandleAsync(cancellationToken),
            quiet => Ok(QuietHoursResponse.Of(quiet)));

    /// <summary>Saves the quiet hours.</summary>
    [HttpPut(Name = "SaveQuietHours")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Choose when your phones stay silent. Requires discovery:use.")]
    [EndpointDescription("They count for every phone of the account. In these hours notifications go to the list in the app only. When the hours end, each phone gets one alert if something is still unread. Three things come through: a change or cancellation of a plan that starts within 12 hours, its reminder, and an accepted WE CAN NOW invitation. from and until are HH:mm and differ; timeZone is a name such as Asia/Kathmandu, and the app sends the new one when the phone travels. A wrong value returns 400 invalid_input with field.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> SaveQuietHoursAsync(SaveQuietHoursRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await saveQuietHoursHandler.HandleAsync(
            new SaveQuietHoursCommand(request.IsOn, request.From, request.Until, request.TimeZone), cancellationToken));
    }
}
