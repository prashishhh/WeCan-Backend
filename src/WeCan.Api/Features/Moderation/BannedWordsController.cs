using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Login;
using WeCan.Api.Features.Moderation.ListBannedWords;
using WeCan.Api.Features.Staff;
using WeCan.Application.Features.Moderation.AddBannedWord;
using WeCan.Application.Features.Moderation.BannedWords;
using WeCan.Application.Features.Moderation.ListBannedWords;
using WeCan.Application.Features.Moderation.RemoveBannedWord;

namespace WeCan.Api.Features.Moderation;

/// <summary>The words that public texts must not hold (decision C23).</summary>
/// <remarks>A word travels in the body and never in an address, so it stays out of access logs.</remarks>
[ApiController]
[Route("api/v1/staff/banned-words")]
[RequiresTokenServer]
[Authorize(Policy = Policies.WorkAsStaff)]
[EnableRateLimiting(RateLimits.Staff)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class BannedWordsController(ListBannedWordsHandler listBannedWordsHandler,
    AddBannedWordHandler addBannedWordHandler, RemoveBannedWordHandler removeBannedWordHandler) : ControllerBase
{
    /// <summary>Lists the banned words.</summary>
    [HttpGet(Name = "ListBannedWords")]
    [EndpointSummary("Staff: the banned words.")]
    [EndpointDescription("The whole list, by language and then by word. Letter case, accents, spacing and Nepali spelling variants are covered by one entry.")]
    [ProducesResponseType<BannedWordListResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> ListBannedWordsAsync(CancellationToken cancellationToken) =>
        await listBannedWordsHandler.HandleAsync(cancellationToken) is { } words
            ? Ok(BannedWordListResponse.From(words)) : Forbid(StaffAuthentication.SchemeName);

    /// <summary>Adds a banned word.</summary>
    [HttpPost(Name = "AddBannedWord")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: ban a word or short phrase.")]
    [EndpointDescription("Works on every server within a minute, for texts saved from then on. Texts that are already public stay. Only whole words match. Returns 409 already_listed, and 400 invalid_input with the field.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> AddBannedWordAsync(BannedWordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Answer(await addBannedWordHandler.HandleAsync(request.Word, request.Language, request.Reason,
            cancellationToken));
    }

    /// <summary>Removes a banned word.</summary>
    [HttpPost("removal", Name = "RemoveBannedWord")]
    [Consumes("application/json")]
    [RequestSizeLimit(4096)]
    [EndpointSummary("Staff: allow a banned word again.")]
    [EndpointDescription("Works on every server within a minute. Returns 404 not_found when the word is not on the list in this language, and 400 invalid_input with the field.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> RemoveBannedWordAsync(BannedWordRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Answer(await removeBannedWordHandler.HandleAsync(request.Word, request.Language, request.Reason,
            cancellationToken));
    }

    private IActionResult Answer(BannedWordResult result) => result switch
    {
        BannedWordResult.Changed => NoContent(),
        BannedWordResult.Invalid invalid => StaffProblems.Invalid(this, invalid.Field),
        BannedWordResult.AlreadyListed =>
            DiscoveryProblems.Coded(this, StatusCodes.Status409Conflict, "already_listed"),
        BannedWordResult.NotFound => DiscoveryProblems.Coded(this, StatusCodes.Status404NotFound, "not_found"),
        BannedWordResult.Forbidden => Forbid(StaffAuthentication.SchemeName),
        _ => throw new InvalidOperationException("Unexpected banned word outcome.")
    };
}
