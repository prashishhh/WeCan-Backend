using WeCan.Api.Features.Connections;
using WeCan.Api.Features.People;
using WeCan.Application.Features.Now.Sessions;

namespace WeCan.Api.Features.Now.GetOwnNow;

/// <summary>The caller's own side of WE CAN NOW.</summary>
/// <param name="Session">The open session, or null.</param>
/// <param name="LastChoices">What the newest session of the last 30 days said, to fill in the form, or null.</param>
/// <param name="InvitationsLeft">
/// How many invitations the caller can still send. Each one sent counts for 24 hours, whatever became of it.
/// </param>
public sealed record OwnNowResponse(OwnNowSessionResponse? Session, NowDetailsResponse? LastChoices,
    int InvitationsLeft)
{
    /// <summary>Maps the application's state to the contract.</summary>
    internal static OwnNowResponse From(OwnNow own) => new(
        own.Session is { } session ? OwnNowSessionResponse.From(session) : null,
        own.LastChoices is { } last ? NowDetailsResponse.From(last) : null, own.InvitationsLeft);
}

/// <summary>The caller's open session.</summary>
/// <param name="SessionId">Its identifier.</param>
/// <param name="Status">active, matched or paused. Others see only an active one.</param>
/// <param name="Details">What it says.</param>
/// <param name="WaitingInvitations">How many invitations wait for an answer.</param>
/// <param name="Match">The person whose invitation was accepted, or null.</param>
public sealed record OwnNowSessionResponse(Guid SessionId, string Status, NowDetailsResponse Details,
    int WaitingInvitations, NowMatchResponse? Match)
{
    /// <summary>Maps the application's session to the contract.</summary>
    internal static OwnNowSessionResponse From(OwnNowSession session) => new(session.Id, session.StatusCode,
        NowDetailsResponse.From(session.Details), session.WaitingInvitations,
        session.Match is { } match
            ? new NowMatchResponse(match.InvitationId, PersonResponse.From(match.Person),
                PersonContactResponse.From(match.Contact), match.ConversationId)
            : null);
}

/// <summary>An accepted invitation.</summary>
/// <param name="InvitationId">Its identifier.</param>
/// <param name="Person">Its sender.</param>
/// <param name="Contact">What is between the sender and the caller.</param>
/// <param name="ConversationId">The chat of the two people, opened with chat:use.</param>
public sealed record NowMatchResponse(Guid InvitationId, PersonResponse Person, PersonContactResponse Contact,
    Guid ConversationId);
