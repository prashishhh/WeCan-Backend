using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Communities.CreateCommunityPost;
using WeCan.Api.Features.Communities.CreateCommunityReply;
using WeCan.Api.Features.Communities.ListCommunityPosts;
using WeCan.Api.Features.Communities.ListCommunityReplies;
using WeCan.Api.Features.Communities.MarkCommunityRead;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Communities.CreateCommunityPost;
using WeCan.Application.Features.Communities.CreateCommunityReply;
using WeCan.Application.Features.Communities.DeleteCommunityPost;
using WeCan.Application.Features.Communities.DeleteCommunityReply;
using WeCan.Application.Features.Communities.GetCommunityPost;
using WeCan.Application.Features.Communities.ListCommunityPosts;
using WeCan.Application.Features.Communities.ListCommunityReplies;
using WeCan.Application.Features.Communities.MarkCommunityRead;

namespace WeCan.Api.Features.Communities;

/// <summary>What the members of a community write.</summary>
[ApiController]
[Route("api/v1/communities")]
[RequiresTokenServer]
[Authorize(Policy = Policies.UseDiscovery)]
[EnableRateLimiting(RateLimits.Discovery)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests, "application/problem+json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError, "application/problem+json")]
public sealed class CommunityPostsController(
    ListCommunityPostsHandler listCommunityPostsHandler,
    CreateCommunityPostHandler createCommunityPostHandler,
    GetCommunityPostHandler getCommunityPostHandler,
    DeleteCommunityPostHandler deleteCommunityPostHandler,
    ListCommunityRepliesHandler listCommunityRepliesHandler,
    CreateCommunityReplyHandler createCommunityReplyHandler,
    DeleteCommunityReplyHandler deleteCommunityReplyHandler,
    MarkCommunityReadHandler markCommunityReadHandler) : ControllerBase
{
    /// <summary>Lists posts.</summary>
    [HttpGet("{communityId:guid}/posts", Name = "ListCommunityPosts")]
    [EndpointSummary("List the posts of a community, the newest first. Requires discovery:use.")]
    [EndpointDescription("Everyone reads the posts of a public community, and only members those of a private or invite-only one. A deleted post stays with author and text null while replies to it are left. After a block, neither person gets the other's posts. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. A wrong value returns 400 invalid_input. Returns 403 role_required for a caller who sees the community and may not read its posts, and 404 not_found otherwise.")]
    [ProducesResponseType<CommunityPostListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListCommunityPostsAsync(Guid communityId, string? cursor, int? limit,
        CancellationToken cancellationToken) =>
        this.Answer(await listCommunityPostsHandler.HandleAsync(communityId, cursor, limit, cancellationToken),
            page => Ok(CommunityPostListResponse.From(page)));

    /// <summary>Writes a post.</summary>
    [HttpPost("{communityId:guid}/posts", Name = "CreateCommunityPost")]
    [Consumes("application/json")]
    [RequestSizeLimit(16384)]
    [EndpointSummary("Write a post as a member. Requires discovery:use.")]
    [EndpointDescription("clientPostId: a random UUID created once per post. Sending again with the same one saves nothing new and returns the first post, so repeat it after a lost answer. text: up to 2,000 characters. Returns 400 invalid_input or text_not_allowed with field; 409 profile_incomplete with missing when no approved photo is left; 409 not_open before staff opened the community, read_only while it has no owner or community_closed; 403 role_required for a caller who sees the community and is no member; 404 not_found otherwise; and 429 rate_limited with Retry-After after 20 posts in 24 hours.")]
    [ProducesResponseType<CreateCommunityPostResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CreateCommunityPostAsync(Guid communityId, CreateCommunityPostRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await createCommunityPostHandler.HandleAsync(communityId, request.ClientPostId, request.Text,
            cancellationToken), id => StatusCode(StatusCodes.Status201Created, new CreateCommunityPostResponse(id)));
    }

    /// <summary>Opens a post.</summary>
    [HttpGet("posts/{postId:guid}", Name = "GetCommunityPost")]
    [EndpointSummary("Open one post, for example from a notification. Requires discovery:use.")]
    [EndpointDescription("Returns 404 not_found for a post the caller may not read, whatever the reason, and for a deleted one without replies.")]
    [ProducesResponseType<CommunityPostResponse>(StatusCodes.Status200OK, "application/json")]
    public async Task<IActionResult> GetCommunityPostAsync(Guid postId, CancellationToken cancellationToken) =>
        this.Answer(await getCommunityPostHandler.HandleAsync(postId, cancellationToken),
            post => Ok(CommunityPostResponse.From(post)));

    /// <summary>Deletes a post.</summary>
    [HttpDelete("posts/{postId:guid}", Name = "DeleteCommunityPost")]
    [EndpointSummary("Delete your own post, or any as a moderator, admin or the owner. Requires discovery:use.")]
    [EndpointDescription("The text is gone for good and the replies of others stay. An author can do this also after leaving. Deleting again gives the same answer. Returns 403 role_required for another member's post without the role, and 404 not_found for a post the caller may not read.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteCommunityPostAsync(Guid postId, CancellationToken cancellationToken) =>
        this.Answer(await deleteCommunityPostHandler.HandleAsync(postId, cancellationToken));

    /// <summary>Lists replies.</summary>
    [HttpGet("posts/{postId:guid}/replies", Name = "ListCommunityReplies")]
    [EndpointSummary("List the replies to a post, the oldest first. Requires discovery:use.")]
    [EndpointDescription("A deleted reply stays with author and text null. After a block, neither person gets the other's replies. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. A wrong value returns 400 invalid_input. Returns 404 not_found for a post the caller may not read.")]
    [ProducesResponseType<CommunityReplyListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListCommunityRepliesAsync(Guid postId, string? cursor, int? limit,
        CancellationToken cancellationToken) =>
        this.Answer(await listCommunityRepliesHandler.HandleAsync(postId, cursor, limit, cancellationToken),
            page => Ok(CommunityReplyListResponse.From(page)));

    /// <summary>Writes a reply.</summary>
    [HttpPost("posts/{postId:guid}/replies", Name = "CreateCommunityReply")]
    [Consumes("application/json")]
    [RequestSizeLimit(8192)]
    [EndpointSummary("Reply to a post as a member. Requires discovery:use.")]
    [EndpointDescription("The author of the post is told. clientReplyId: a random UUID created once per reply; sending again with the same one returns the first reply. text: up to 1,000 characters. Returns 400 invalid_input or text_not_allowed with field; 409 post_deleted; 409 profile_incomplete with missing when no approved photo is left; 409 read_only while the community has no owner or community_closed; 403 role_required for a caller who reads the post and is no member; 404 not_found for a post the caller may not read; and 429 rate_limited with Retry-After after 100 replies in 24 hours.")]
    [ProducesResponseType<CreateCommunityReplyResponse>(StatusCodes.Status201Created, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> CreateCommunityReplyAsync(Guid postId, CreateCommunityReplyRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await createCommunityReplyHandler.HandleAsync(postId, request.ClientReplyId, request.Text,
            cancellationToken), id => StatusCode(StatusCodes.Status201Created, new CreateCommunityReplyResponse(id)));
    }

    /// <summary>Deletes a reply.</summary>
    [HttpDelete("replies/{replyId:guid}", Name = "DeleteCommunityReply")]
    [EndpointSummary("Delete your own reply, or any as a moderator, admin or the owner. Requires discovery:use.")]
    [EndpointDescription("The text is gone for good and its place stays. An author can do this also after leaving. Deleting again gives the same answer. Returns 403 role_required for another member's reply without the role, and 404 not_found for a reply the caller may not read.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteCommunityReplyAsync(Guid replyId, CancellationToken cancellationToken) =>
        this.Answer(await deleteCommunityReplyHandler.HandleAsync(replyId, cancellationToken));

    /// <summary>Remembers what was read.</summary>
    [HttpPut("{communityId:guid}/read", Name = "MarkCommunityRead")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Mark the posts of a community as seen, up to one of them. Requires discovery:use.")]
    [EndpointDescription("newPosts of the community counts only what came after it. An older post than before changes nothing. Nobody else learns what a member has read. Returns 403 role_required for a caller who sees the community and is no member, and 404 not_found otherwise, also for a post of another community.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> MarkCommunityReadAsync(Guid communityId, MarkCommunityReadRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await markCommunityReadHandler.HandleAsync(communityId, request.PostId, cancellationToken));
    }
}
