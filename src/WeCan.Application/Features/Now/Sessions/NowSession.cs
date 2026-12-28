using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Now;
using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Now.Sessions;

/// <summary>What a session says, for its publisher and for everyone who sees it.</summary>
/// <param name="Intents">What the publisher looks for.</param>
/// <param name="Category">What they want to do, or null.</param>
/// <param name="Note">Their words, or null.</param>
/// <param name="Area">The city or municipality. No position is ever stored.</param>
/// <param name="Audience">Who sees it.</param>
/// <param name="StartsAt">When it started.</param>
/// <param name="EndsAt">When its time is over.</param>
public sealed record NowDetails(IReadOnlyList<Intent> Intents, Choice? Category, string? Note, AreaChoice Area,
    NowAudience Audience, DateTimeOffset StartsAt, DateTimeOffset EndsAt)
{
    /// <summary>The stable codes of the intents.</summary>
    public IReadOnlyList<string> IntentCodeList => [.. Intents.Select(IntentCodes.Code)];

    /// <summary>The stable code of the audience.</summary>
    public string AudienceCode => NowCodes.Code(Audience);

    /// <summary>The length in minutes, as it was chosen or made longer.</summary>
    public int Minutes => (int)(EndsAt - StartsAt).TotalMinutes;
}

/// <summary>A session that the caller can answer with an invitation.</summary>
/// <param name="Id">The session.</param>
/// <param name="Person">Its publisher.</param>
/// <param name="Contact">What is between the publisher and the caller.</param>
/// <param name="Details">What it says.</param>
/// <param name="Invited">Whether the caller sent an invitation to it before, whatever became of that.</param>
public sealed record NowCard(Guid Id, PersonName Person, PersonContact Contact, NowDetails Details, bool Invited);

/// <summary>The caller's own open session.</summary>
/// <param name="Id">The session.</param>
/// <param name="Status">Active, matched or paused.</param>
/// <param name="Details">What it says.</param>
/// <param name="WaitingInvitations">How many invitations wait for an answer.</param>
/// <param name="Match">The accepted invitation, or null.</param>
public sealed record OwnNowSession(Guid Id, NowStatus Status, NowDetails Details, int WaitingInvitations,
    NowMatch? Match)
{
    /// <summary>The stable code of the state.</summary>
    public string StatusCode => NowCodes.Code(Status);
}

/// <summary>The person whose invitation was accepted.</summary>
/// <param name="InvitationId">The invitation.</param>
/// <param name="Person">Its sender.</param>
/// <param name="Contact">What is between the sender and the caller.</param>
/// <param name="ConversationId">The chat of the two people.</param>
public sealed record NowMatch(Guid InvitationId, PersonName Person, PersonContact Contact, Guid ConversationId);

/// <summary>The caller's own side of WE CAN NOW.</summary>
/// <param name="Session">The open session, or null.</param>
/// <param name="LastChoices">What the newest session said, to fill in the form, or null.</param>
/// <param name="InvitationsLeft">How many invitations the caller can still send at the moment.</param>
public sealed record OwnNow(OwnNowSession? Session, NowDetails? LastChoices, int InvitationsLeft);
