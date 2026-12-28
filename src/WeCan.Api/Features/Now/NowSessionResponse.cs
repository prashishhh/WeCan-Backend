using WeCan.Api.Features.Connections;
using WeCan.Api.Features.People;
using WeCan.Application.Features.Now.Sessions;

namespace WeCan.Api.Features.Now;

/// <summary>Someone who is free right now.</summary>
/// <param name="SessionId">The session.</param>
/// <param name="Person">Its publisher.</param>
/// <param name="Contact">What is between the publisher and the caller.</param>
/// <param name="Details">What it says.</param>
/// <param name="Invited">Whether the caller sent an invitation to this session before. A second one is refused.</param>
public sealed record NowSessionResponse(Guid SessionId, PersonResponse Person, PersonContactResponse Contact,
    NowDetailsResponse Details, bool Invited)
{
    /// <summary>Maps the application's card to the contract.</summary>
    internal static NowSessionResponse From(NowCard card) => new(card.Id, PersonResponse.From(card.Person),
        PersonContactResponse.From(card.Contact), NowDetailsResponse.From(card.Details), card.Invited);
}
