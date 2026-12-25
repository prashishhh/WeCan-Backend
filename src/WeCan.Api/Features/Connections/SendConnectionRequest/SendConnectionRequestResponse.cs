namespace WeCan.Api.Features.Connections.SendConnectionRequest;

/// <summary>The request that now waits for an answer.</summary>
/// <param name="RequestId">Its identifier.</param>
/// <param name="ExpiresAt">When it stops waiting, in UTC.</param>
public sealed record SendConnectionRequestResponse(Guid RequestId, DateTimeOffset ExpiresAt);
