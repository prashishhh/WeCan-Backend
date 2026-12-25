using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Connections.ListConnections;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Connections.ListConnections;
using WeCan.Application.Features.Connections.RemoveConnection;

namespace WeCan.Api.Features.Connections;

/// <summary>The people the caller is connected with.</summary>
[ApiController]
[Route("api/v1/connections")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class ConnectionsController(ListConnectionsHandler listConnectionsHandler,
    RemoveConnectionHandler removeConnectionHandler) : ControllerBase
{
    /// <summary>Lists the connections.</summary>
    [HttpGet(Name = "ListConnections")]
    [EndpointSummary("List the people you are connected with. Requires discovery:use.")]
    [EndpointDescription("The newest connection first. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. An unknown cursor or limit returns 400 invalid_input.")]
    [ProducesResponseType<ConnectionListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListConnectionsAsync([FromQuery] string? cursor, [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        await listConnectionsHandler.HandleAsync(cursor, limit, cancellationToken) switch
        {
            ListConnectionsResult.Found found => Ok(ConnectionListResponse.From(found.Page)),
            ListConnectionsResult.Invalid =>
                DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "invalid_input"),
            ListConnectionsResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ListConnectionsResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected connection list outcome.")
        };

    /// <summary>Ends a connection.</summary>
    [HttpDelete("{connectionId:guid}", Name = "RemoveConnection")]
    [EndpointSummary("End a connection. Requires discovery:use.")]
    [EndpointDescription("Either person can, at any time, and the other is not told. Their chat accepts no new messages, unless they also met another way, and stays readable. Removing it again gives the same answer. Returns 404 not_found for a connection that is not the caller's.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> RemoveConnectionAsync(Guid connectionId, CancellationToken cancellationToken) =>
        await removeConnectionHandler.HandleAsync(connectionId, cancellationToken) switch
        {
            RemoveConnectionResult.Removed => NoContent(),
            RemoveConnectionResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            RemoveConnectionResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            RemoveConnectionResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected removal outcome.")
        };
}
