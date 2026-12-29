using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Users.ChangeDisplayName;
using WeCan.Api.Features.Users.ChangeUsername;
using WeCan.Api.Features.Users.CheckNewUsername;
using WeCan.Api.Features.Users.GetAccountNames;
using WeCan.Application.Features.Users.ChangeDisplayName;
using WeCan.Application.Features.Users.ChangeUsername;
using WeCan.Application.Features.Users.CheckNewUsername;
using WeCan.Application.Features.Users.GetAccountNames;

namespace WeCan.Api.Features.Users;

/// <summary>Reading and changing the caller's own display name and username from the app's "Edit profile" screen.</summary>
/// <remarks>
/// Only the account's own WeCan access token reaches these routes: reading needs <c>profile:read</c>, and changing
/// a name or checking a new one needs <c>profile:edit</c>. The account is always the token's own; no identifier is taken from the request.
/// </remarks>
[ApiController]
[Route("api/v1/account/names")]
[RequiresTokenServer]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class AccountNamesController(GetAccountNamesHandler getAccountNamesHandler,
    ChangeDisplayNameHandler changeDisplayNameHandler, CheckNewUsernameHandler checkNewUsernameHandler,
    ChangeUsernameHandler changeUsernameHandler) : ControllerBase
{
    /// <summary>Returns the caller's names and when each may next change.</summary>
    [HttpGet(Name = "GetAccountNames")]
    [Authorize(Policy = Policies.ReadOwnProfile)]
    [EndpointSummary("Read your display name and username. Requires profile:read.")]
    [EndpointDescription("Returns the display name, the username and when each may next change (null: now). The display name may change once every 14 days and the username once every 30 days, counted from the last change. displayNameRequired and usernameRequired are true after staff required a new one: others then see a placeholder, and the app asks for a new name.")]
    [ProducesResponseType<AccountNamesResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetAccountNamesAsync(CancellationToken cancellationToken) =>
        await getAccountNamesHandler.HandleAsync(cancellationToken) switch
        {
            GetAccountNamesResult.Found found => Ok(new AccountNamesResponse(found.DisplayName, found.Username,
                found.DisplayNameChangeableAt, found.UsernameChangeableAt, found.DisplayNameRequired,
                found.UsernameRequired)),
            GetAccountNamesResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected account names outcome.")
        };

    /// <summary>Changes the caller's display name.</summary>
    [HttpPut("display-name", Name = "ChangeDisplayName")]
    [Authorize(Policy = Policies.EditOwnProfile)]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Change your display name, once every 14 days. Requires profile:edit.")]
    [EndpointDescription("1–50 visible characters in any script, emoji included; other people may use the same name. The full name is not changed. Sending the current name again succeeds and starts no wait. A change within 14 days of the last one returns 409 change_too_soon with nextChangeAt; an invalid name returns 400 invalid_display_name. A name with a banned word, one that looks like the WeCan team, or one that staff refused before returns 400 name_not_allowed. After staff required a new name, it can be chosen without a wait.")]
    [ProducesResponseType<ChangeDisplayNameResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ChangeDisplayNameAsync(ChangeDisplayNameRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await changeDisplayNameHandler.HandleAsync(request.DisplayName, cancellationToken) switch
        {
            ChangeDisplayNameResult.Changed changed =>
                Ok(new ChangeDisplayNameResponse(changed.DisplayName, changed.NextChangeAt)),
            ChangeDisplayNameResult.Invalid => CodedProblem(StatusCodes.Status400BadRequest, "invalid_display_name"),
            ChangeDisplayNameResult.NotAllowed => CodedProblem(StatusCodes.Status400BadRequest, "name_not_allowed"),
            ChangeDisplayNameResult.TooSoon wait => TooSoon(wait.NextChangeAt),
            ChangeDisplayNameResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected display name outcome.")
        };
    }

    /// <summary>Tells the caller whether a username is free, as at sign-up.</summary>
    [HttpGet("username-availability", Name = "CheckNewUsername")]
    [Authorize(Policy = Policies.EditOwnProfile)]
    [EnableRateLimiting(RateLimits.UsernameCheck)]
    [EndpointSummary("Check a username before changing to it, without reserving it. Requires profile:edit.")]
    [EndpointDescription("The same answers as the check at sign-up. Use 3–30 ASCII letters, digits, underscores or periods. No leading, trailing or consecutive periods. Reserved names are invalid (400 invalid_input). A name with a banned word, one that looks like the WeCan team, or one that staff refused before returns 400 name_not_allowed. Your current username is available. The answer does not say who has a name or why it is not free, nor whether you may change yours yet: usernameChangeableAt says that. Up to 60 checks a minute.")]
    [ProducesResponseType<CheckNewUsernameResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
    public async Task<IActionResult> CheckNewUsernameAsync([FromQuery, Required] string username,
        CancellationToken cancellationToken)
    {
        if (Request.Query.Count != 1 || Request.Query["username"].Count != 1)
        {
            return BadRequest();
        }

        return await checkNewUsernameHandler.HandleAsync(username, cancellationToken) switch
        {
            CheckNewUsernameResult.Checked check => Ok(new CheckNewUsernameResponse(check.Username, check.Available)),
            CheckNewUsernameResult.Invalid => Problem(statusCode: StatusCodes.Status400BadRequest),
            CheckNewUsernameResult.NotAllowed => CodedProblem(StatusCodes.Status400BadRequest, "name_not_allowed"),
            CheckNewUsernameResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected username check outcome.")
        };
    }

    /// <summary>Changes the caller's username.</summary>
    [HttpPut("username", Name = "ChangeUsername")]
    [Authorize(Policy = Policies.EditOwnProfile)]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Change your username, once every 30 days. Requires profile:edit.")]
    [EndpointDescription("3–30 ASCII letters, digits, underscores or periods, with no leading, trailing or consecutive periods; reserved names are invalid. Stored in lowercase, so a change of letter case alone is no change and starts no wait. The old username stays unavailable to everyone for 30 days. Returns 400 invalid_username, 400 name_not_allowed for a banned word or a name that looks like the WeCan team, 409 username_unavailable, or 409 change_too_soon with nextChangeAt within 30 days of the last change. After staff required a new username, it can be chosen without a wait.")]
    [ProducesResponseType<ChangeUsernameResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ChangeUsernameAsync(ChangeUsernameRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await changeUsernameHandler.HandleAsync(request.Username, cancellationToken) switch
        {
            ChangeUsernameResult.Changed changed => Ok(new ChangeUsernameResponse(changed.Username, changed.NextChangeAt)),
            ChangeUsernameResult.Invalid => CodedProblem(StatusCodes.Status400BadRequest, "invalid_username"),
            ChangeUsernameResult.NotAllowed => CodedProblem(StatusCodes.Status400BadRequest, "name_not_allowed"),
            ChangeUsernameResult.TooSoon wait => TooSoon(wait.NextChangeAt),
            ChangeUsernameResult.Unavailable => CodedProblem(StatusCodes.Status409Conflict, "username_unavailable"),
            ChangeUsernameResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected username outcome.")
        };
    }

    // The app shows the date from nextChangeAt instead of a generic message.
    private ObjectResult TooSoon(DateTimeOffset nextChangeAt)
    {
        var problem = CodedProblem(StatusCodes.Status409Conflict, "change_too_soon");
        ((ProblemDetails)problem.Value!).Extensions["nextChangeAt"] = nextChangeAt;
        return problem;
    }

    // The shared factory already supplies a generic code. Replace it after creation to avoid a duplicate key.
    private ObjectResult CodedProblem(int status, string code)
    {
        var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, status);
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
