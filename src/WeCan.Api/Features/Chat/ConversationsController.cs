using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Chat.ListConversations;
using WeCan.Api.Features.Chat.MarkConversationRead;
using WeCan.Api.Features.Chat.MuteConversation;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Chat.GetConversation;
using WeCan.Application.Features.Chat.LeaveConversation;
using WeCan.Application.Features.Chat.ListConversations;
using WeCan.Application.Features.Chat.MarkConversationRead;
using WeCan.Application.Features.Chat.MuteConversation;

namespace WeCan.Api.Features.Chat;

/// <summary>The caller's chats.</summary>
/// <remarks>A chat the caller is not in, or left, looks like one that does not exist.</remarks>
[ApiController]
[Route("api/v1/conversations")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseChat)]
[EnableRateLimiting(RateLimits.Chat)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class ConversationsController(ListConversationsHandler listConversationsHandler,
    GetConversationHandler getConversationHandler, MarkConversationReadHandler markConversationReadHandler,
    LeaveConversationHandler leaveConversationHandler, MuteConversationHandler muteConversationHandler) : ControllerBase
{
    /// <summary>Lists the chats.</summary>
    [HttpGet(Name = "ListConversations")]
    [EndpointSummary("List your chats. Requires chat:use.")]
    [EndpointDescription("The last active first, also those that accept no new messages. A chat opens when a connection request is accepted. metThrough: connection, now_invitation or application; ignore an unknown one. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. An unknown cursor or limit returns 400 invalid_input.")]
    [ProducesResponseType<ConversationListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListConversationsAsync([FromQuery] string? cursor, [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        await listConversationsHandler.HandleAsync(cursor, limit, cancellationToken) switch
        {
            ListConversationsResult.Found found => Ok(ConversationListResponse.From(found.Page)),
            ListConversationsResult.Invalid => Coded(StatusCodes.Status400BadRequest, "invalid_input"),
            ListConversationsResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ListConversationsResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected ListConversations outcome.")
        };

    /// <summary>Opens one chat.</summary>
    [HttpGet("{conversationId:guid}", Name = "GetConversation")]
    [EndpointSummary("Read one chat: who it is with and whether it accepts messages. Requires chat:use.")]
    [EndpointDescription("Returns 404 not_found for a chat the caller is not in or left.")]
    [ProducesResponseType<ConversationResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> GetConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
        await getConversationHandler.HandleAsync(conversationId, cancellationToken) switch
        {
            GetConversationResult.Found found => Ok(ConversationResponse.From(found.Conversation)),
            GetConversationResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            GetConversationResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            GetConversationResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected GetConversation outcome.")
        };

    /// <summary>Marks a chat as read up to a message.</summary>
    [HttpPut("{conversationId:guid}/read", Name = "MarkConversationRead")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Mark a chat as read up to a message. Requires chat:use.")]
    [EndpointDescription("The other person is not told. An earlier place than before changes nothing, and one past the end means the end. Reading to the end takes back the notification about the chat. A sequence below 1 returns 400 invalid_input, and a chat the caller is not in returns 404 not_found.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> MarkConversationReadAsync(Guid conversationId,
        MarkConversationReadRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await markConversationReadHandler.HandleAsync(conversationId, request.Sequence, cancellationToken) switch
        {
            MarkConversationReadResult.Marked => NoContent(),
            MarkConversationReadResult.Invalid => Coded(StatusCodes.Status400BadRequest, "invalid_input"),
            MarkConversationReadResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            MarkConversationReadResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            MarkConversationReadResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected MarkConversationRead outcome.")
        };
    }

    /// <summary>Turns the phone alerts of a chat off or on.</summary>
    [HttpPut("{conversationId:guid}/mute", Name = "MuteConversation")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Turn the phone alerts of one chat off or on. Requires chat:use.")]
    [EndpointDescription("Nobody else is told. New messages still arrive in the app and in its notification list. It counts at once, also for an alert that waits, on every phone of the caller, and stays until the caller changes it. Returns 404 not_found for a chat the caller is not in or left.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> MuteConversationAsync(Guid conversationId, MuteConversationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await muteConversationHandler.HandleAsync(conversationId, request.Muted, cancellationToken) switch
        {
            MuteConversationResult.Saved => NoContent(),
            MuteConversationResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            MuteConversationResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            MuteConversationResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected MuteConversation outcome.")
        };
    }

    /// <summary>Leaves a chat.</summary>
    [HttpPost("{conversationId:guid}/leave", Name = "LeaveConversation")]
    [EndpointSummary("Leave a chat. Requires chat:use.")]
    [EndpointDescription("The chat disappears for the caller and accepts no new messages from either person. The other one keeps what was written. Leaving does not end a connection. The same chat returns when the two agree to be in contact again. Leaving again gives the same answer. The chat of an activity can be left once it is closed; before that, 409 leave_activity_first, and the person leaves the activity. Returns 404 not_found for a chat the caller was never in.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> LeaveConversationAsync(Guid conversationId,
        CancellationToken cancellationToken) =>
        await leaveConversationHandler.HandleAsync(conversationId, cancellationToken) switch
        {
            LeaveConversationResult.Left => NoContent(),
            LeaveConversationResult.ActivityOpen => Coded(StatusCodes.Status409Conflict, "leave_activity_first"),
            LeaveConversationResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            LeaveConversationResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            LeaveConversationResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected LeaveConversation outcome.")
        };

    private ObjectResult Coded(int status, string code) => DiscoveryProblems.Coded(this, status, code);
}
