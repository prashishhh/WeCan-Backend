namespace WeCan.Api.Features.Connections.AcceptConnectionRequest;

/// <summary>The connection that an accepted request became.</summary>
/// <param name="ConnectionId">Its identifier.</param>
/// <param name="ConversationId">The chat of the two people, opened with chat:use.</param>
public sealed record AcceptConnectionRequestResponse(Guid ConnectionId, Guid ConversationId);
