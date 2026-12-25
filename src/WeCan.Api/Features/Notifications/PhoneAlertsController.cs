using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Notifications.GetNotificationSettings;
using WeCan.Api.Features.Notifications.RegisterPhone;
using WeCan.Api.Features.Notifications.SaveNotificationSettings;
using WeCan.Application.Features.Notifications.GetNotificationSettings;
using WeCan.Application.Features.Notifications.RegisterPhone;
using WeCan.Application.Features.Notifications.RemovePhone;
using WeCan.Application.Features.Notifications.SaveNotificationSettings;

namespace WeCan.Api.Features.Notifications;

/// <summary>The caller's phones, and what they want to hear about there.</summary>
[ApiController]
[Route("api/v1/notifications")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class PhoneAlertsController(GetNotificationSettingsHandler getNotificationSettingsHandler,
    SaveNotificationSettingsHandler saveNotificationSettingsHandler, RegisterPhoneHandler registerPhoneHandler,
    RemovePhoneHandler removePhoneHandler) : ControllerBase
{
    /// <summary>Shows the alert settings.</summary>
    [HttpGet("settings", Name = "GetNotificationSettings")]
    [EndpointSummary("Show which alerts you want on your phones. Requires discovery:use.")]
    [EndpointDescription("Everything is on until it is changed. The settings count for every phone of the account, and never for the list of notifications in the app.")]
    [ProducesResponseType<NotificationSettingsResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetNotificationSettingsAsync(CancellationToken cancellationToken) =>
        this.Answer(await getNotificationSettingsHandler.HandleAsync(cancellationToken),
            settings => Ok(NotificationSettingsResponse.From(settings)));

    /// <summary>Saves the alert settings.</summary>
    [HttpPut("settings", Name = "SaveNotificationSettings")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Choose which alerts you want on your phones. Requires discovery:use.")]
    [EndpointDescription("All six switches are required: messages, requests, invitations, answers, changes and reminders. A missing one returns 400 invalid_input with field. The change also counts for alerts that wait to be sent.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> SaveNotificationSettingsAsync(SaveNotificationSettingsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await saveNotificationSettingsHandler.HandleAsync(
            new SaveNotificationSettingsCommand(request.Messages, request.Requests, request.Invitations,
                request.Answers, request.Changes, request.Reminders), cancellationToken));
    }

    /// <summary>Registers the phone the caller is using.</summary>
    [HttpPut("devices/{installationId:guid}", Name = "RegisterPhone")]
    [Consumes("application/json")]
    [RequestSizeLimit(4 * 1024)]
    [EndpointSummary("Let alerts reach this phone. Requires discovery:use.")]
    [EndpointDescription("The app calls it at every start once the person allowed alerts, and when registrationId or the language changed. installationId: a random UUID that the app makes when it is installed and keeps. registrationId: the Firebase installation ID. language: en or ne. A phone belongs to the account that registered it last. Alerts stop when this sign-in ends, and a phone that did not call for 60 days is forgotten. A wrong value returns 400 invalid_input with field.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> RegisterPhoneAsync(Guid installationId, RegisterPhoneRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await registerPhoneHandler.HandleAsync(installationId, request.RegistrationId,
            request.Language, cancellationToken));
    }

    /// <summary>Forgets a phone.</summary>
    [HttpDelete("devices/{installationId:guid}", Name = "RemovePhone")]
    [EndpointSummary("Stop alerts on a phone. Requires discovery:use.")]
    [EndpointDescription("The app calls it before it signs out, and when the person takes back the permission. Removing a phone that is not there gives the same answer.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> RemovePhoneAsync(Guid installationId, CancellationToken cancellationToken) =>
        this.Answer(await removePhoneHandler.HandleAsync(installationId, cancellationToken));
}
