using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Discovery.ListSavedItems;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Discovery.ListSavedItems;
using WeCan.Application.Features.Discovery.RemoveSavedItem;
using WeCan.Application.Features.Discovery.SaveItem;

namespace WeCan.Api.Features.Discovery;

/// <summary>The caller's own list of saved items across Discovery.</summary>
/// <remarks>Only the caller sees the list. Nobody learns who saved their activity, event or listing.</remarks>
[ApiController]
[Route("api/v1/saved")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class SavedItemsController(ListSavedItemsHandler listSavedItemsHandler, SaveItemHandler saveItemHandler,
    RemoveSavedItemHandler removeSavedItemHandler) : ControllerBase
{
    /// <summary>Lists the saved items.</summary>
    [HttpGet(Name = "ListSavedItems")]
    [EndpointSummary("List what you saved. Requires discovery:use.")]
    [EndpointDescription("The last saved first. Each item is checked again: available is false, without a reason, when it was cancelled, hidden or removed. type: activity, community, event, place or opportunity lists only these, and without it all are listed. category has the form of the cards. host is the host of an activity as on its card, otherwise null. cover is null for an activity, for an opportunity and while no approved photo is there. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. An unknown type, cursor or limit returns 400 invalid_input.")]
    [ProducesResponseType<SavedItemListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListSavedItemsAsync([FromQuery] string? type, [FromQuery] string? cursor,
        [FromQuery] int? limit, CancellationToken cancellationToken) =>
        await listSavedItemsHandler.HandleAsync(type, cursor, limit, cancellationToken) switch
        {
            ListSavedItemsResult.Found found => Ok(SavedItemListResponse.From(found.Page)),
            ListSavedItemsResult.Invalid =>
                DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "invalid_input"),
            ListSavedItemsResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ListSavedItemsResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected saved list outcome.")
        };

    /// <summary>Saves an item.</summary>
    [HttpPut("{type}/{id:guid}", Name = "SaveItem")]
    [EndpointSummary("Save an item for later. Requires discovery:use.")]
    [EndpointDescription("type: activity, community, event, place or opportunity. Saving it again changes nothing. Returns 404 not_found for an item you cannot see, whatever the reason, and 409 saved_list_full at 500 items.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SaveItemAsync(string type, Guid id, CancellationToken cancellationToken) =>
        await saveItemHandler.HandleAsync(type, id, cancellationToken) switch
        {
            SaveItemResult.Saved => NoContent(),
            SaveItemResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            SaveItemResult.Full => DiscoveryProblems.Coded(this, StatusCodes.Status409Conflict, "saved_list_full"),
            SaveItemResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            SaveItemResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected save outcome.")
        };

    /// <summary>Removes an item from the list.</summary>
    [HttpDelete("{type}/{id:guid}", Name = "RemoveSavedItem")]
    [EndpointSummary("Remove a saved item. Requires discovery:use.")]
    [EndpointDescription("Also works for an item that is no longer available. Returns 204 whether or not it was saved, and 404 not_found for an unknown type.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> RemoveSavedItemAsync(string type, Guid id, CancellationToken cancellationToken) =>
        await removeSavedItemHandler.HandleAsync(type, id, cancellationToken) switch
        {
            RemoveSavedItemResult.Removed => NoContent(),
            RemoveSavedItemResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            RemoveSavedItemResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            RemoveSavedItemResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected removal outcome.")
        };
}
