namespace WeCan.Api.Features.Events.SendEventUpdate;

/// <summary>The sent update.</summary>
/// <param name="UpdateId">Its identifier.</param>
public sealed record SendEventUpdateResponse(Guid UpdateId);
