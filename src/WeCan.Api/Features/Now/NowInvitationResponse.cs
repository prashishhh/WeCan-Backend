using WeCan.Api.Features.Connections;
using WeCan.Api.Features.People;
using WeCan.Application.Features.Now.Invitations;

namespace WeCan.Api.Features.Now;

/// <summary>One invitation.</summary>
/// <param name="InvitationId">Its identifier.</param>
/// <param name="Direction">received or sent, seen from the caller.</param>
/// <param name="SessionId">The session it is for.</param>
/// <param name="Details">What the session says, so both know what the meeting is about.</param>
/// <param name="Person">The sender of a received invitation, or the publisher of the session.</param>
/// <param name="Contact">What is between that person and the caller.</param>
/// <param name="Status">pending or accepted.</param>
/// <param name="Note">The sender's words, or null.</param>
/// <param name="ConversationId">The chat of the two people once it is accepted, otherwise null.</param>
/// <param name="SentAt">When it was sent, in UTC.</param>
/// <param name="SessionEndsAt">When the time of the session is over, in UTC.</param>
public sealed record NowInvitationResponse(Guid InvitationId, string Direction, Guid SessionId,
    NowDetailsResponse Details, PersonResponse Person, PersonContactResponse Contact, string Status, string? Note,
    Guid? ConversationId, DateTimeOffset SentAt, DateTimeOffset SessionEndsAt)
{
    /// <summary>Maps the application's invitation to the contract.</summary>
    internal static NowInvitationResponse From(NowInvitation invitation) => new(invitation.Id,
        invitation.DirectionCode, invitation.SessionId, NowDetailsResponse.From(invitation.Details),
        PersonResponse.From(invitation.Person), PersonContactResponse.From(invitation.Contact), invitation.StatusCode,
        invitation.Note, invitation.ConversationId, invitation.SentAt, invitation.Details.EndsAt);
}
