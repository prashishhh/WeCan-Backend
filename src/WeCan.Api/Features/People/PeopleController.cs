using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.People.BrowsePeople;
using WeCan.Api.Features.People.BrowsePeopleCards;
using WeCan.Api.Features.People.ChoosePerson;
using WeCan.Api.Features.People.GetPerson;
using WeCan.Application.Features.People.BrowsePeople;
using WeCan.Application.Features.People.BrowsePeopleCards;
using WeCan.Application.Features.People.ChoosePerson;
using WeCan.Application.Features.People.FindPersonByUsername;
using WeCan.Application.Features.People.GetPerson;
using WeCan.Application.Features.People.UndoPersonChoice;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.People;

/// <summary>Finding other people, opening their profile and deciding about their card.</summary>
/// <remarks>
/// Somebody who hid, was suspended or blocked the caller looks like a person who does not exist, in the list and by
/// identifier.
/// </remarks>
[ApiController]
[Route("api/v1/people")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class PeopleController(BrowsePeopleHandler browsePeopleHandler, GetPersonHandler getPersonHandler,
    FindPersonByUsernameHandler findPersonByUsernameHandler, BrowsePeopleCardsHandler browsePeopleCardsHandler,
    ChoosePersonHandler choosePersonHandler, UndoPersonChoiceHandler undoPersonChoiceHandler) : ControllerBase
{
    /// <summary>Lists people.</summary>
    [HttpGet(Name = "BrowsePeople")]
    [EndpointSummary("Browse people who chose to appear. Requires discovery:use.")]
    [EndpointDescription("The best fitting first, from all of Nepal. A hidden caller can browse too. intent, interest and language can be repeated and find people with at least one of the values; without intent, the caller's own count. area takes one area code. minAge and maxAge, 18–120, find only people who show their age. limit: 1–50, 20 by default. Send nextCursor back as cursor with the same filter; it is null on the last page, and after 1,000 people. An empty list never says why: offer the person a wider filter. A wrong value returns 400 invalid_input, and an unfinished setup 409 profile_incomplete with missing; a photo that waits for staff is no obstacle. An account reads up to 60 pages an hour; after that the answer is 429 rate_limited with Retry-After. Returns 404 not_found while People is switched off.")]
    [ProducesResponseType<PeopleListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> BrowsePeopleAsync([FromQuery] BrowsePeopleQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Answer(await browsePeopleHandler.HandleAsync(query.ToCommand(), cancellationToken),
            PeopleListResponse.From);
    }

    /// <summary>Lists the next cards to swipe.</summary>
    [HttpGet("cards", Name = "BrowsePeopleCards")]
    [EndpointSummary("Get the next cards of people to swipe. Requires discovery:use.")]
    [EndpointDescription("The people, cards, filters and order of the list, without anybody the caller already chose about, is connected with or has a waiting request with. Whoever declined a person's request, or was connected with them, does not get their card for 30 days. There is no cursor: a card leaves with the choice about it, so ask again for the next ones, and show each userId once. An empty list means that nobody is left for this filter. limit: 1–50, 20 by default. Everything else is as in the list, with the same answers and the same shared limit of 60 pages an hour. Returns 404 not_found while People or swiping is switched off.")]
    [ProducesResponseType<PeopleCardsResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> BrowsePeopleCardsAsync([FromQuery] BrowsePeopleCardsQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Answer(await browsePeopleCardsHandler.HandleAsync(query.ToCommand(), cancellationToken),
            PeopleCardsResponse.From);
    }

    /// <summary>Saves what the caller decided about a card.</summary>
    [HttpPut("{userId:guid}/choice", Name = "ChoosePerson")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Swipe a person's card: connect, or not now. Requires discovery:use.")]
    [EndpointDescription("choice: connect (swipe right) or not_now (swipe left). It is private: nobody is told, and state saved says nothing about the other person. When both want to connect, the answer is state connected with connectionId and conversationId, their chat is open, and the other person gets connection_matched. A wish to connect waits 90 days, and not_now keeps the card away for 30. Choosing again replaces the choice. Returns 400 invalid_input for another choice or the caller's own account; 404 not_found for a person who cannot be seen, whatever the reason, and while People or swiping is switched off; 409 profile_hidden for connect when the caller does not appear in People, 409 request_already_waiting with requestId and direction for connect, or 409 already_connected with connectionId; and 429 rate_limited with Retry-After after 50 times connect or 500 choices in 24 hours. A choice that is taken back still counts.")]
    [ProducesResponseType<ChoosePersonResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ChoosePersonAsync(Guid userId, ChoosePersonRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return await choosePersonHandler.HandleAsync(userId, request.Choice, cancellationToken) switch
        {
            ChoosePersonResult.Saved => Ok(new ChoosePersonResponse("saved", null, null)),
            ChoosePersonResult.Connected connected =>
                Ok(new ChoosePersonResponse("connected", connected.ConnectionId, connected.ConversationId)),
            ChoosePersonResult.Invalid =>
                DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "invalid_input"),
            ChoosePersonResult.AlreadyConnected connected => DiscoveryProblems.Coded(this,
                StatusCodes.Status409Conflict, "already_connected", ("connectionId", connected.ConnectionId)),
            ChoosePersonResult.RequestWaiting waiting => DiscoveryProblems.Coded(this, StatusCodes.Status409Conflict,
                "request_already_waiting", ("requestId", waiting.RequestId),
                ("direction", waiting.IsSent ? "sent" : "received")),
            ChoosePersonResult.CallerHidden =>
                DiscoveryProblems.Coded(this, StatusCodes.Status409Conflict, "profile_hidden"),
            ChoosePersonResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            ChoosePersonResult.LimitReached limit => DiscoveryProblems.LimitReached(this, limit.RetryAfter),
            ChoosePersonResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            ChoosePersonResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected choice outcome.")
        };
    }

    /// <summary>Takes back what the caller decided about a card.</summary>
    [HttpDelete("{userId:guid}/choice", Name = "UndoPersonChoice")]
    [EndpointSummary("Undo a swipe. Requires discovery:use.")]
    [EndpointDescription("The card can come again. The answer is the same when there was no choice, and for every userId. A connection that came of a choice stays: end it with RemoveConnection. Returns 404 not_found while People or swiping is switched off.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> UndoPersonChoiceAsync(Guid userId, CancellationToken cancellationToken) =>
        await undoPersonChoiceHandler.HandleAsync(userId, cancellationToken) switch
        {
            UndoPersonChoiceResult.Undone => NoContent(),
            UndoPersonChoiceResult.NotFound =>
                DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            UndoPersonChoiceResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            UndoPersonChoiceResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected choice outcome.")
        };

    /// <summary>Opens one person's profile.</summary>
    [HttpGet("{userId:guid}", Name = "GetPerson")]
    [EndpointSummary("Open the profile of a person who chose to appear. Requires discovery:use.")]
    [EndpointDescription("Everything is checked again, so a card seen earlier opens nothing that is hidden now. person.contact says whether to offer a request, an answer or nothing. request holds the introduction and expiresAt of a request this person sent to the caller, while person.contact.state is request_received, and is null otherwise. A profile is reported with its userId, and a single photo with its id. Returns 404 not_found for a person who cannot be seen, whatever the reason, for the caller's own account, and while People is switched off, and 409 profile_incomplete as in the list. An account opens up to 100 profiles an hour; after that the answer is 429 rate_limited with Retry-After.")]
    [ProducesResponseType<PersonProfileResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetPersonAsync(Guid userId, CancellationToken cancellationToken) =>
        Answer(await getPersonHandler.HandleAsync(userId, cancellationToken));

    /// <summary>Opens the profile of the person with one exact username.</summary>
    [HttpGet("by-username", Name = "FindPersonByUsername")]
    [EndpointSummary("Open the profile of the person with this exact username. Requires discovery:use.")]
    [EndpointDescription("username is the whole name without @; capitals do not matter. There is no search for a part of a name, a display name, an email address or a phone number. Goals and interests are not compared. Everything else is as when a profile is opened by its userId: the same answer, the same 404 not_found for a person who cannot be seen, for a name that nobody has and for the caller's own, and the same limit of 100 profiles an hour, which every attempt counts towards.")]
    [ProducesResponseType<PersonProfileResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> FindPersonByUsernameAsync([FromQuery] string? username,
        CancellationToken cancellationToken) =>
        Answer(await findPersonByUsernameHandler.HandleAsync(username, cancellationToken));

    private IActionResult Answer<T>(BrowsePeopleResult result, Func<RankedPage<PersonCard>, T> map) => result switch
    {
        BrowsePeopleResult.Found found => Ok(map(found.Page)),
        BrowsePeopleResult.Invalid => DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "invalid_input"),
        BrowsePeopleResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
        BrowsePeopleResult.Incomplete incomplete => DiscoveryProblems.Incomplete(this, incomplete.Missing),
        BrowsePeopleResult.LimitReached limit => DiscoveryProblems.LimitReached(this, limit.RetryAfter),
        BrowsePeopleResult.NotEligible => DiscoveryProblems.NotAvailable(this),
        BrowsePeopleResult.Forbidden => Forbid(),
        _ => throw new InvalidOperationException("Unexpected people list outcome.")
    };

    private IActionResult Answer(GetPersonResult result) => result switch
    {
        GetPersonResult.Found found => Ok(PersonProfileResponse.From(found.Person, found.Request)),
        GetPersonResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
        GetPersonResult.Incomplete incomplete => DiscoveryProblems.Incomplete(this, incomplete.Missing),
        GetPersonResult.LimitReached limit => DiscoveryProblems.LimitReached(this, limit.RetryAfter),
        GetPersonResult.NotEligible => DiscoveryProblems.NotAvailable(this),
        GetPersonResult.Forbidden => Forbid(),
        _ => throw new InvalidOperationException("Unexpected profile outcome.")
    };
}
