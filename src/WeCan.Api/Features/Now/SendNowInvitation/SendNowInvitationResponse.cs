namespace WeCan.Api.Features.Now.SendNowInvitation;

/// <summary>The invitation that now waits for an answer.</summary>
/// <param name="InvitationId">Its identifier.</param>
public sealed record SendNowInvitationResponse(Guid InvitationId);
