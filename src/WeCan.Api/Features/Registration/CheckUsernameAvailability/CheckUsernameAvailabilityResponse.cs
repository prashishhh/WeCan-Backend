namespace WeCan.Api.Features.Registration.CheckUsernameAvailability;

/// <summary>Point-in-time availability without ownership information or hold details.</summary>
public sealed record CheckUsernameAvailabilityResponse(string Username, bool Available);
