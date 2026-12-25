namespace WeCan.Api.Features.Events.CreateEvent;

/// <summary>The saved draft.</summary>
/// <param name="EventId">Its identifier.</param>
public sealed record CreateEventResponse(Guid EventId);
