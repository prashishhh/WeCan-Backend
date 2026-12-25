using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Safety.ListBlocks;
using WeCan.Application.Features.Safety.BlockUser;
using WeCan.Application.Features.Safety.ListBlocks;
using WeCan.Application.Features.Safety.UnblockUser;

namespace WeCan.Api.Features.Safety;

/// <summary>Blocking people, unblocking them, and the caller's own block list.</summary>
/// <remarks>
/// Only the caller's own blocks can be read or changed. No answer tells whether another person blocked the caller.
/// </remarks>
[ApiController]
[Route("api/v1/blocks")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class BlocksController(ListBlocksHandler listBlocksHandler, BlockUserHandler blockUserHandler,
    UnblockUserHandler unblockUserHandler) : ControllerBase
{
    /// <summary>Lists the people the caller blocked.</summary>
    [HttpGet(Name = "ListBlocks")]
    [EndpointSummary("List the people you blocked. Requires discovery:use.")]
    [EndpointDescription("The newest block first. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. An unknown cursor or limit returns 400 invalid_input.")]
    [ProducesResponseType<BlockListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListBlocksAsync([FromQuery] string? cursor, [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        await listBlocksHandler.HandleAsync(cursor, limit, cancellationToken) switch
        {
            ListBlocksResult.Found found => Ok(BlockListResponse.From(found.Page)),
            ListBlocksResult.Invalid => DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "invalid_input"),
            ListBlocksResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ListBlocksResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected block list outcome.")
        };

    /// <summary>Blocks a person.</summary>
    [HttpPut("{userId:guid}", Name = "BlockUser")]
    [EndpointSummary("Block a person. Requires discovery:use.")]
    [EndpointDescription("Works at once and in both directions: neither finds, opens or contacts the other. The person is not told. Blocking someone again changes nothing. Returns 404 not_found for an unknown or deleted account, and 400 invalid_input for the caller's own.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> BlockUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await blockUserHandler.HandleAsync(userId, cancellationToken) switch
        {
            BlockUserResult.Blocked => NoContent(),
            BlockUserResult.Oneself => DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "invalid_input"),
            BlockUserResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            BlockUserResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            BlockUserResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected block outcome.")
        };

    /// <summary>Removes the caller's block on a person.</summary>
    [HttpDelete("{userId:guid}", Name = "UnblockUser")]
    [EndpointSummary("Unblock a person. Requires discovery:use.")]
    [EndpointDescription("Removes your own block and restores nothing it ended. Always returns 204, also for someone you never blocked, so the answer never hints that the other person blocked you.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UnblockUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await unblockUserHandler.HandleAsync(userId, cancellationToken) switch
        {
            UnblockUserResult.Unblocked => NoContent(),
            UnblockUserResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            UnblockUserResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected unblock outcome.")
        };
}
