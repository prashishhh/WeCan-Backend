namespace WeCan.Api.Features.Now.StartNowSession;

/// <summary>The session that now runs.</summary>
/// <param name="SessionId">Its identifier.</param>
/// <param name="EndsAt">When its time is over, in UTC.</param>
public sealed record StartNowSessionResponse(Guid SessionId, DateTimeOffset EndsAt);
