namespace WeCan.Api.Features.Now.ExtendNowSession;

/// <summary>The session with its new length.</summary>
/// <param name="EndsAt">When its time is over, in UTC.</param>
public sealed record ExtendNowSessionResponse(DateTimeOffset EndsAt);
