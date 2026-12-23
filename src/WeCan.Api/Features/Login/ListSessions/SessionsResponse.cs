namespace WeCan.Api.Features.Login.ListSessions;

/// <summary>The devices signed in to the caller's account, most recently used first.</summary>
/// <param name="Sessions">The devices.</param>
public sealed record SessionsResponse(IReadOnlyList<SessionResponse> Sessions);

/// <summary>One signed-in device. Holds no network address or token material.</summary>
/// <param name="Id">The session identifier, used to sign the device out.</param>
/// <param name="Device">The device kind, such as iPhone or Android device, taken from its browser.</param>
/// <param name="SignedInAt">When the device signed in, in UTC.</param>
/// <param name="LastUsedAt">When the device last renewed its tokens, in UTC.</param>
/// <param name="Current">Whether this is the device making the request.</param>
public sealed record SessionResponse(Guid Id, string Device, DateTimeOffset SignedInAt, DateTimeOffset LastUsedAt,
    bool Current);
