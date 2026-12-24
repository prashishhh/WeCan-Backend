using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WeCan.Api.Common;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Api.Features.Users.GetCurrentUser;

[ApiController]
[Route("api/v1/users")]
public sealed class UsersController(GetCurrentUserHandler handler) : ControllerBase
{
    [HttpGet("me", Name = "GetCurrentUser")]
    [Authorize(Policy = Policies.ReadOwnProfile)]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [EndpointSummary("Read the signed-in user's profile. Requires profile:read.")]
    [ProducesResponseType<CurrentUserResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
    public async Task<ActionResult<CurrentUserResponse>> GetCurrentUserAsync(CancellationToken cancellationToken)
    {
        var result = await handler.HandleAsync(cancellationToken);
        return result switch
        {
            GetCurrentUserResult.Found user => Ok(new CurrentUserResponse(user.Id, user.DisplayName)),
            GetCurrentUserResult.Forbidden => Forbid(),
            GetCurrentUserResult.NotFound => NotFound(),
            _ => throw new InvalidOperationException("Unexpected profile outcome.")
        };
    }
}
