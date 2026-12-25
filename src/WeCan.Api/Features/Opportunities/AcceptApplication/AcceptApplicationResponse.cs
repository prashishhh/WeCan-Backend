namespace WeCan.Api.Features.Opportunities.AcceptApplication;

/// <summary>What an accepted application opened.</summary>
/// <param name="ConversationId">The chat of the two people, opened with chat:use.</param>
public sealed record AcceptApplicationResponse(Guid ConversationId);
