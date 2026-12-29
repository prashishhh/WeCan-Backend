using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Profiles.ChangeDiscoveryVisibility;
using WeCan.Api.Features.Profiles.GetDiscoveryProfile;
using WeCan.Api.Features.Profiles.SaveDiscoveryProfile;
using WeCan.Application.Features.Profiles.ChangeDiscoveryVisibility;
using WeCan.Application.Features.Profiles.GetDiscoveryProfile;
using WeCan.Application.Features.Profiles.SaveDiscoveryProfile;

namespace WeCan.Api.Features.Profiles;

/// <summary>Setting up, editing, showing and hiding the caller's own Discovery profile.</summary>
/// <remarks>
/// Only the account's own WeCan access token with <c>discovery:use</c> reaches these routes. The account is always the
/// token's own; no identifier is taken from the request. Nothing here returns another person's profile.
/// </remarks>
[ApiController]
[Route("api/v1/discovery/profile")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class DiscoveryProfileController(GetDiscoveryProfileHandler getDiscoveryProfileHandler,
    SaveDiscoveryProfileHandler saveDiscoveryProfileHandler,
    ChangeDiscoveryVisibilityHandler changeDiscoveryVisibilityHandler) : ControllerBase
{
    /// <summary>Returns the caller's profile and what it still needs.</summary>
    [HttpGet(Name = "GetDiscoveryProfile")]
    [EndpointSummary("Read your own Discovery profile. Requires discovery:use.")]
    [EndpointDescription("Returns every answer, empty before the first save, whether the profile is visible to others, and missing: the required fields still empty (intents, interests, area, bio, photo). consentDocument is what the person accepts before appearing, or null while none is published. age is the caller's own age in years, also while showAge is false, when others do not see it. An account that is not active, has no birth date or is under 18 gets 403 discovery_not_available.")]
    [ProducesResponseType<DiscoveryProfileResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetDiscoveryProfileAsync(CancellationToken cancellationToken) =>
        await getDiscoveryProfileHandler.HandleAsync(cancellationToken) switch
        {
            GetDiscoveryProfileResult.Found found => Ok(DiscoveryProfileResponse.From(found.Profile)),
            GetDiscoveryProfileResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            GetDiscoveryProfileResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected Discovery profile outcome.")
        };

    /// <summary>Replaces the caller's answers.</summary>
    [HttpPut(Name = "SaveDiscoveryProfile")]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    [EndpointSummary("Save your Discovery answers, finished or not. Requires discovery:use.")]
    [EndpointDescription("Replaces every answer. An empty list or null keeps a question open, so an unfinished setup can be saved; saving never makes the profile visible. intents: friendship, socializing, activities, study, fitness, exploration, professional_networking. Up to 10 interests and 5 languages, by code and without repeats. bio: 20–300 characters. Returns 400 invalid_intents, invalid_interests, invalid_area, invalid_bio, invalid_languages, or contact_details_not_allowed for a phone number, email address or link in the bio, and text_not_allowed for a banned word in it. A visible profile must stay complete: 409 profile_incomplete names the fields in missing. The answer is the saved profile, with age as when reading it.")]
    [ProducesResponseType<DiscoveryProfileResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SaveDiscoveryProfileAsync(SaveDiscoveryProfileRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var command = new SaveDiscoveryProfileCommand(request.Intents, request.Interests, request.AreaCode,
            request.Bio, request.Languages, request.ShowAge);
        return await saveDiscoveryProfileHandler.HandleAsync(command, cancellationToken) switch
        {
            SaveDiscoveryProfileResult.Saved saved => Ok(DiscoveryProfileResponse.From(saved.Profile)),
            SaveDiscoveryProfileResult.InvalidIntents => Invalid("invalid_intents"),
            SaveDiscoveryProfileResult.InvalidInterests => Invalid("invalid_interests"),
            SaveDiscoveryProfileResult.InvalidArea => Invalid("invalid_area"),
            SaveDiscoveryProfileResult.InvalidBio => Invalid("invalid_bio"),
            SaveDiscoveryProfileResult.ContactDetails => Invalid("contact_details_not_allowed"),
            SaveDiscoveryProfileResult.TextNotAllowed => Invalid("text_not_allowed"),
            SaveDiscoveryProfileResult.InvalidLanguages => Invalid("invalid_languages"),
            SaveDiscoveryProfileResult.Incomplete incomplete => DiscoveryProblems.Incomplete(this, incomplete.Missing),
            SaveDiscoveryProfileResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            SaveDiscoveryProfileResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected Discovery save outcome.")
        };
    }

    /// <summary>Shows the caller's profile to others, or hides it.</summary>
    [HttpPut("visibility", Name = "ChangeDiscoveryVisibility")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Appear in Discovery, or hide. Requires discovery:use.")]
    [EndpointDescription("To appear, send visible true with the documentId of the current consentDocument the person accepted. Every required field must be filled in, including a photo approved by staff, or 409 profile_incomplete names the fields in missing. 409 consent_outdated means a newer document was published: read the profile again and show it. 503 consent_unavailable means none is published. Hiding always works, takes effect at once and withdraws the consent. Sending the current state again changes nothing.")]
    [ProducesResponseType<ChangeDiscoveryVisibilityResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> ChangeDiscoveryVisibilityAsync(ChangeDiscoveryVisibilityRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await changeDiscoveryVisibilityHandler.HandleAsync(request.Visible, request.ConsentDocumentId,
            cancellationToken) switch
        {
            ChangeDiscoveryVisibilityResult.Changed changed =>
                Ok(new ChangeDiscoveryVisibilityResponse(changed.Visible)),
            ChangeDiscoveryVisibilityResult.ConsentRequired => Invalid("invalid_input"),
            ChangeDiscoveryVisibilityResult.Incomplete incomplete =>
                DiscoveryProblems.Incomplete(this, incomplete.Missing),
            ChangeDiscoveryVisibilityResult.ConsentOutdated =>
                DiscoveryProblems.Coded(this, StatusCodes.Status409Conflict, "consent_outdated"),
            ChangeDiscoveryVisibilityResult.ConsentUnavailable =>
                DiscoveryProblems.Coded(this, StatusCodes.Status503ServiceUnavailable, "consent_unavailable"),
            ChangeDiscoveryVisibilityResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ChangeDiscoveryVisibilityResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected Discovery visibility outcome.")
        };
    }

    private ObjectResult Invalid(string code) => DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, code);
}
