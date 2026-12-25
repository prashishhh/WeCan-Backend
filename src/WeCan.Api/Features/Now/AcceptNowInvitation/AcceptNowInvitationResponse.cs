namespace WeCan.Api.Features.Now.AcceptNowInvitation;

/// <summary>What an accepted invitation opened.</summary>
/// <param name="ConversationId">The chat of the two people, opened with chat:use.</param>
public sealed record AcceptNowInvitationResponse(Guid ConversationId);
