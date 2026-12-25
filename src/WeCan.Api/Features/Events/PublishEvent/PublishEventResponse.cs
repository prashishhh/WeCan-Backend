namespace WeCan.Api.Features.Events.PublishEvent;

/// <summary>What became of the draft.</summary>
/// <param name="Status">published, or waiting_for_check while staff look at it.</param>
public sealed record PublishEventResponse(string Status);
