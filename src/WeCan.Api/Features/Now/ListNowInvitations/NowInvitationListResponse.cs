using WeCan.Api.Features.Connections;
using WeCan.Application.Features.Now.Invitations;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Now.ListNowInvitations;

/// <summary>One page of invitations in one direction.</summary>
/// <param name="Items">The newest first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record NowInvitationListResponse(IReadOnlyList<NowInvitationResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static NowInvitationListResponse From(Page<NowInvitation> page) => new(
        [.. page.Items.Select(item => new NowInvitationResponse(item.Id, item.SessionId,
            PersonResponse.From(item.Person), item.StatusCode, item.Note, item.ConversationId, item.SentAt,
            item.SessionEndsAt))],
        page.Next?.Encode());
}

/// <summary>One invitation.</summary>
/// <param name="InvitationId">Its identifier.</param>
/// <param name="SessionId">The session it is for.</param>
/// <param name="Person">The sender of a received invitation, or the publisher of the session.</param>
/// <param name="Status">pending or accepted.</param>
/// <param name="Note">The sender's words, or null.</param>
/// <param name="ConversationId">The chat of the two people once it is accepted, otherwise null.</param>
/// <param name="SentAt">When it was sent, in UTC.</param>
/// <param name="SessionEndsAt">When the time of the session is over, in UTC.</param>
public sealed record NowInvitationResponse(Guid InvitationId, Guid SessionId, PersonResponse Person, string Status,
    string? Note, Guid? ConversationId, DateTimeOffset SentAt, DateTimeOffset SessionEndsAt);
