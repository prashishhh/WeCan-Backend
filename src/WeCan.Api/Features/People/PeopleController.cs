using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.People.BrowsePeople;
using WeCan.Api.Features.People.GetPerson;
using WeCan.Application.Features.People.BrowsePeople;
using WeCan.Application.Features.People.FindPersonByUsername;
using WeCan.Application.Features.People.GetPerson;

namespace WeCan.Api.Features.People;

/// <summary>Finding other people and opening their profile.</summary>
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
    FindPersonByUsernameHandler findPersonByUsernameHandler) : ControllerBase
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
        return await browsePeopleHandler.HandleAsync(query.ToCommand(), cancellationToken) switch
        {
            BrowsePeopleResult.Found found => Ok(PeopleListResponse.From(found.Page)),
            BrowsePeopleResult.Invalid =>
                DiscoveryProblems.Coded(this, StatusCodes.Status400BadRequest, "invalid_input"),
            BrowsePeopleResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
            BrowsePeopleResult.Incomplete incomplete => DiscoveryProblems.Incomplete(this, incomplete.Missing),
            BrowsePeopleResult.LimitReached limit => DiscoveryProblems.LimitReached(this, limit.RetryAfter),
            BrowsePeopleResult.NotEligible => DiscoveryProblems.NotAvailable(this),
            BrowsePeopleResult.Forbidden => Forbid(),
            _ => throw new InvalidOperationException("Unexpected people list outcome.")
        };
    }

    /// <summary>Opens one person's profile.</summary>
    [HttpGet("{userId:guid}", Name = "GetPerson")]
    [EndpointSummary("Open the profile of a person who chose to appear. Requires discovery:use.")]
    [EndpointDescription("Everything is checked again, so a card seen earlier opens nothing that is hidden now. person.contact says whether to offer a request, an answer or nothing. A profile is reported with its userId, and a single photo with its id. Returns 404 not_found for a person who cannot be seen, whatever the reason, for the caller's own account, and while People is switched off, and 409 profile_incomplete as in the list. An account opens up to 100 profiles an hour; after that the answer is 429 rate_limited with Retry-After.")]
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

    private IActionResult Answer(GetPersonResult result) => result switch
    {
        GetPersonResult.Found found => Ok(PersonProfileResponse.From(found.Person)),
        GetPersonResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
        GetPersonResult.Incomplete incomplete => DiscoveryProblems.Incomplete(this, incomplete.Missing),
        GetPersonResult.LimitReached limit => DiscoveryProblems.LimitReached(this, limit.RetryAfter),
        GetPersonResult.NotEligible => DiscoveryProblems.NotAvailable(this),
        GetPersonResult.Forbidden => Forbid(),
        _ => throw new InvalidOperationException("Unexpected profile outcome.")
    };
}
