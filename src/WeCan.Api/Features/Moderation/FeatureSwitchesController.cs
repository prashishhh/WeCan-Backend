using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.ListFeatureSwitches;
using WeCan.Api.Features.Moderation.SetFeatureSwitch;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.ListFeatureSwitches;
using WeCan.Application.Features.Moderation.SetFeatureSwitch;

namespace WeCan.Api.Features.Moderation;

/// <summary>The switches of the Discovery features, for managers only.</summary>
/// <remarks>
/// An operator with access to the database can still close everything there, for an emergency in which the dashboard or
/// its sign-in does not work.
/// </remarks>
[ApiController]
[Route("api/v1/staff/features")]
[RequiresTokenServer]
[Authorize(Policy = Policies.ManageStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class FeatureSwitchesController(ListFeatureSwitchesHandler listFeatureSwitchesHandler,
    SetFeatureSwitchHandler setFeatureSwitchHandler) : ControllerBase
{
    /// <summary>Lists the switches.</summary>
    [HttpGet(Name = "ListFeatureSwitches")]
    [EndpointSummary("Staff, manager only: which features are open, and who changed them last.")]
    [EndpointDescription("changedBy and reason are null when the last change was made on the server, or when nobody changed the switch yet. Earlier changes are in the record of staff actions.")]
    [ProducesResponseType<FeatureSwitchListResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> ListFeatureSwitchesAsync(CancellationToken cancellationToken) =>
        await listFeatureSwitchesHandler.HandleAsync(cancellationToken) is { } switches
            ? Ok(FeatureSwitchListResponse.From(switches)) : Forbid(StaffAuthentication.SchemeName);

    /// <summary>Opens or closes a feature.</summary>
    [HttpPut("{feature}", Name = "SetFeatureSwitch")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff, manager only: open or close a feature for everybody.")]
    [EndpointDescription("Every server follows within 15 seconds. A closed feature answers 404 and shows its content nowhere. Nothing is deleted. confirm must repeat the code of the feature. Needs an authenticator code from the last 10 minutes (403 confirmation_required) and joins the record of staff actions. Returns 400 invalid_input with the field, 404 not_found for an unknown feature, and 409 already_set when the switch is in that position already.")]
    [ProducesResponseType<FeatureSwitchResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SetFeatureSwitchAsync(string feature, SetFeatureSwitchRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await setFeatureSwitchHandler.HandleAsync(feature, request.IsOn, request.Confirm, request.Reason,
                cancellationToken) switch
        {
            SetFeatureSwitchResult.Changed changed => Ok(FeatureSwitchResponse.From(changed.Switch)),
            SetFeatureSwitchResult.Invalid invalid => StaffProblems.Invalid(this, invalid.Field),
            SetFeatureSwitchResult.NotFound =>
                DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            SetFeatureSwitchResult.AlreadySet =>
                DiscoveryProblems.Coded(this, StatusCodes.Status409Conflict, "already_set"),
            SetFeatureSwitchResult.ConfirmationRequired => StaffProblems.ConfirmationRequired(this),
            SetFeatureSwitchResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
            _ => throw new InvalidOperationException("Unexpected switch outcome.")
        };
    }
}
