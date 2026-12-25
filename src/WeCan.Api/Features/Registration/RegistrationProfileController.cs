using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Registration.CheckUsernameAvailability;
using WeCan.Api.Features.Registration.GetRegistrationProgress;
using WeCan.Api.Features.Registration.SavePersonalDetails;
using WeCan.Api.Features.Registration.SaveUsername;
using WeCan.Api.Features.Registration.SuggestUsernames;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.CheckUsernameAvailability;
using WeCan.Application.Features.Registration.GetRegistrationProgress;
using WeCan.Application.Features.Registration.SavePersonalDetails;
using WeCan.Application.Features.Registration.SaveUsername;
using WeCan.Application.Features.Registration.SuggestUsernames;

namespace WeCan.Api.Features.Registration;

/// <summary>Protected draft steps. A normal account access token cannot authorize these operations.</summary>
[ApiController]
[Route("api/v1/registration")]
[Authorize(Policy = Policies.EditRegistration)]
[EnableRateLimiting(RateLimits.RegistrationProfile)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class RegistrationProfileController(SavePersonalDetailsHandler details,
    CheckUsernameAvailabilityHandler availability, SuggestUsernamesHandler suggestions, SaveUsernameHandler username,
    GetRegistrationProgressHandler progress) : ControllerBase
{
    /// <summary>Restores saved fields for the verified draft without changing its expiry or selecting a consent.</summary>
    [HttpGet("progress", Name = "GetRegistrationProgress")]
    [RequestSizeLimit(0)]
    [EndpointSummary("Resume the verified draft at its first unfinished step.")]
    [EndpointDescription("No body or query. Returns personalDetails, username, consents or complete, the original UTC deadline, saved fields and current documents. Unset fields are null. A missing or stale credential returns verification_required.")]
    [ProducesResponseType<GetRegistrationProgressResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetRegistrationProgressAsync(CancellationToken cancellationToken)
    {
        if (HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true || Request.Query.Count != 0)
        {
            return BadRequest();
        }

        if (await progress.HandleAsync(cancellationToken) is not { } draft)
        {
            return Challenge(RegistrationAuthentication.SchemeName);
        }

        var documents = draft.Documents.Select(document => new RegistrationDocumentResponse(document.DocumentId,
            document.DocumentType, document.Version, document.DocumentUrl, document.RequiredAction)).ToArray();
        return Ok(new GetRegistrationProgressResponse(draft.NextStep, draft.DraftExpiresAt.UtcDateTime,
            draft.FullName, draft.DisplayName, draft.DateOfBirth, draft.Username, documents));
    }

    /// <summary>Stores an eligible applicant's private details and chosen display name together.</summary>
    [HttpPut("personal-details", Name = "SavePersonalDetails")]
    [Consumes("application/json")]
    [RequestSizeLimit(16384)]
    [EndpointSummary("Save the private full name, chosen display name and birth date on the verified draft.")]
    [EndpointDescription("Full name 1–150 and display name 1–50 graphemes. Use YYYY-MM-DD. Age 18 on the UTC date is required. An underage declaration permanently closes the draft and removes its saved details (age_ineligible). A display name with a banned word, or one that looks like the WeCan team, returns 400 name_not_allowed.")]
    [ProducesResponseType<SavePersonalDetailsResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> SavePersonalDetailsAsync(SavePersonalDetailsRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Request.Query.Count != 0)
        {
            return BadRequest();
        }

        return Respond(await details.HandleAsync(request.FullName, request.DisplayName, request.DateOfBirth,
            cancellationToken));
    }

    /// <summary>Checks the normalized handle after personal details have been saved.</summary>
    [HttpGet("username-availability", Name = "CheckUsernameAvailability")]
    [EndpointSummary("Check a username without reserving it. Requires saved personal details.")]
    [EndpointDescription("Use 3–30 ASCII letters, digits, underscores or periods. No leading, trailing or consecutive periods. Reserved names are invalid. A name with a banned word, or one that looks like the WeCan team, returns 400 name_not_allowed.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<CheckUsernameAvailabilityResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> CheckUsernameAvailabilityAsync([FromQuery, Required] string username,
        CancellationToken cancellationToken)
    {
        if (Request.Query.Count != 1 || Request.Query["username"].Count != 1)
        {
            return BadRequest();
        }

        return Respond(await availability.HandleAsync(username, cancellationToken));
    }

    /// <summary>Accepts no name or draft identifier from the client.</summary>
    [HttpPost("username-suggestions", Name = "SuggestUsernames")]
    [RequestSizeLimit(0)]
    [EndpointSummary("Suggest up to five available usernames from the saved full name. Send no body.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<SuggestUsernamesResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> SuggestUsernamesAsync(CancellationToken cancellationToken)
    {
        if (HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true || Request.Query.Count != 0)
        {
            return BadRequest();
        }

        return Respond(await suggestions.HandleAsync(cancellationToken));
    }

    /// <summary>Persists a candidate without claiming the handle.</summary>
    [HttpPut("username", Name = "SaveUsername")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Save an available username on the verified draft. This does not reserve the name.")]
    [EndpointDescription("Same rules as username availability, including name_not_allowed. A conflict returns step_required or username_unavailable.")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<SaveUsernameResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> SaveUsernameAsync(SaveUsernameRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Request.Query.Count != 0)
        {
            return BadRequest();
        }

        return Respond(await username.HandleAsync(request.Username, cancellationToken));
    }

    private IActionResult Respond(ProfileResult result) => result switch
    {
        ProfileResult.DetailsSaved saved => Ok(new SavePersonalDetailsResponse("personalDetails",
            saved.HasUsername ? "consents" : "username")),
        ProfileResult.Availability check => Ok(new CheckUsernameAvailabilityResponse(check.Username, check.Available)),
        ProfileResult.Suggestions names => Ok(new SuggestUsernamesResponse(names.Usernames)),
        ProfileResult.UsernameSaved saved => Ok(new SaveUsernameResponse(saved.Username, "consents")),
        ProfileResult.VerificationRequired => Challenge(RegistrationAuthentication.SchemeName),
        ProfileResult.Invalid => Problem(statusCode: StatusCodes.Status400BadRequest),
        ProfileResult.NameNotAllowed => CodedProblem(StatusCodes.Status400BadRequest, "name_not_allowed"),
        ProfileResult.AgeIneligible => CodedProblem(StatusCodes.Status400BadRequest, "age_ineligible"),
        ProfileResult.StepRequired => CodedProblem(StatusCodes.Status409Conflict, "step_required"),
        ProfileResult.UsernameUnavailable => CodedProblem(StatusCodes.Status409Conflict, "username_unavailable"),
        _ => throw new InvalidOperationException("Unexpected draft outcome.")
    };

    // The shared factory already supplies a generic code. Replace it after creation to avoid a duplicate key.
    private ObjectResult CodedProblem(int status, string code)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status);
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
