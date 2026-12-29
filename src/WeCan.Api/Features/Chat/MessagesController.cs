using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Chat.ReadMessages;
using WeCan.Api.Features.Chat.SendMessage;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Chat.DeleteMessage;
using WeCan.Application.Features.Chat.ReadMessages;
using WeCan.Application.Features.Chat.SendMessage;

namespace WeCan.Api.Features.Chat;

/// <summary>The messages of one chat of the caller.</summary>
/// <remarks>Texts are never logged and never checked for words (decision C23).</remarks>
[ApiController]
[Route("api/v1/conversations/{conversationId:guid}/messages")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseChat)]
[EnableRateLimiting(RateLimits.Chat)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class MessagesController(ReadMessagesHandler readMessagesHandler, SendMessageHandler sendMessageHandler,
    DeleteMessageHandler deleteMessageHandler) : ControllerBase
{
    /// <summary>Reads messages.</summary>
    [HttpGet(Name = "ReadMessages")]
    [EndpointSummary("Read messages of a chat. Requires chat:use.")]
    [EndpointDescription("Without before and after: the newest. before: those just before that sequence, for older ones. after: those just after it, to catch up. Always in the order they were written. hasMore tells whether more follow in that direction. limit: 1–50, 20 by default. before and after together, or a value out of range, return 400 invalid_input. Returns 404 not_found for a chat the caller is not in or left.")]
    [ProducesResponseType<MessageListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> ReadMessagesAsync(Guid conversationId, [FromQuery] long? before,
        [FromQuery] long? after, [FromQuery] int? limit, CancellationToken cancellationToken) =>
        await readMessagesHandler.HandleAsync(conversationId, before, after, limit, cancellationToken) switch
        {
            ReadMessagesResult.Found found => Ok(MessageListResponse.From(found.Page)),
            ReadMessagesResult.Invalid => Coded(StatusCodes.Status400BadRequest, "invalid_input"),
            ReadMessagesResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            ReadMessagesResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ReadMessagesResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected ReadMessages outcome.")
        };

    /// <summary>Sends a message.</summary>
    [HttpPost(Name = "SendMessage")]
    [Consumes("application/json")]
    [RequestSizeLimit(16 * 1024)]
    [EndpointSummary("Send a text message. Requires chat:use.")]
    [EndpointDescription("clientMessageId: a random UUID created once per message. Sending again with the same one stores nothing new and returns the first message, so repeat it after a lost answer. Returns 400 invalid_message for an empty text, one over 2,000 characters or one with control characters; 404 not_found for a chat the caller is not in or left; 409 conversation_closed when it accepts no new messages, whatever the reason; and 429 rate_limited with Retry-After after 60 messages in a minute.")]
    [ProducesResponseType<MessageResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> SendMessageAsync(Guid conversationId, SendMessageRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await sendMessageHandler.HandleAsync(conversationId, request.ClientMessageId, request.Text,
            cancellationToken) switch
        {
            SendMessageResult.Sent sent => Ok(MessageResponse.From(sent.Message)),
            SendMessageResult.Invalid => Coded(StatusCodes.Status400BadRequest, "invalid_message"),
            SendMessageResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            SendMessageResult.Closed => Coded(StatusCodes.Status409Conflict, "conversation_closed"),
            SendMessageResult.LimitReached limit => DiscoveryProblems.LimitReached(this, limit.RetryAfter),
            SendMessageResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            SendMessageResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected SendMessage outcome.")
        };
    }

    /// <summary>Deletes an own message for everyone.</summary>
    [HttpDelete("{messageId:guid}", Name = "DeleteMessage")]
    [EndpointSummary("Delete one of your own messages for everyone. Requires chat:use.")]
    [EndpointDescription("Its text is gone for good. The message keeps its place, sender and time, with text null and deleted true. It works at any time, also when the chat is closed. A report made before keeps its copy for staff. Deleting again gives the same answer. Returns 404 not_found for a message of somebody else, an unknown one, and a chat the caller is not in or left.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> DeleteMessageAsync(Guid conversationId, Guid messageId,
        CancellationToken cancellationToken) =>
        await deleteMessageHandler.HandleAsync(conversationId, messageId, cancellationToken) switch
        {
            DeleteMessageResult.Deleted => NoContent(),
            DeleteMessageResult.NotFound => Coded(StatusCodes.Status404NotFound, "not_found"),
            DeleteMessageResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            DeleteMessageResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected DeleteMessage outcome.")
        };

    private ObjectResult Coded(int status, string code) => DiscoveryProblems.Coded(this, status, code);
}
