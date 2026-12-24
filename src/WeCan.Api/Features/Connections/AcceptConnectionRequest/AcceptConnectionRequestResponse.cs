namespace WeCan.Api.Features.Connections.AcceptConnectionRequest;

/// <summary>The connection that an accepted request became.</summary>
/// <param name="ConnectionId">Its identifier.</param>
public sealed record AcceptConnectionRequestResponse(Guid ConnectionId);
