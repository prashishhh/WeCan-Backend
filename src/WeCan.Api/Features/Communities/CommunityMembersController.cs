using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WeCan.Api.Common;
using WeCan.Api.Features.Communities.ChangeCommunityRole;
using WeCan.Api.Features.Communities.JoinCommunity;
using WeCan.Api.Features.Communities.ListCommunityMembers;
using WeCan.Api.Features.Communities.RemoveCommunityMember;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Communities.AcceptCommunityMember;
using WeCan.Application.Features.Communities.ChangeCommunityRole;
using WeCan.Application.Features.Communities.DeclineCommunityMember;
using WeCan.Application.Features.Communities.InviteToCommunity;
using WeCan.Application.Features.Communities.JoinCommunity;
using WeCan.Application.Features.Communities.LeaveCommunity;
using WeCan.Application.Features.Communities.ListCommunityMembers;
using WeCan.Application.Features.Communities.RemoveCommunityMember;
using WeCan.Application.Features.Communities.TransferCommunity;

namespace WeCan.Api.Features.Communities;

/// <summary>Who belongs to a community, and with which role.</summary>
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
public sealed class CommunityMembersController(
    JoinCommunityHandler joinCommunityHandler,
    LeaveCommunityHandler leaveCommunityHandler,
    InviteToCommunityHandler inviteToCommunityHandler,
    TransferCommunityHandler transferCommunityHandler,
    ListCommunityMembersHandler listCommunityMembersHandler,
    AcceptCommunityMemberHandler acceptCommunityMemberHandler,
    DeclineCommunityMemberHandler declineCommunityMemberHandler,
    RemoveCommunityMemberHandler removeCommunityMemberHandler,
    ChangeCommunityRoleHandler changeCommunityRoleHandler) : ControllerBase
{
    /// <summary>Joins a community or asks to.</summary>
    [HttpPost("{communityId:guid}/join", Name = "JoinCommunity")]
    [EndpointSummary("Join a community, or ask its admins. Requires discovery:use.")]
    [EndpointDescription("status is accepted when the caller is a member now, or pending while an admin has to answer. An invited person is accepted at once, and one who was removed before always has to ask. Joining again gives the same answer. Returns 409 profile_incomplete with missing until the setup is finished and staff approved a photo; 409 request_closed for 30 days after a request was declined; 409 not_open before staff opened it, read_only while it has no owner or community_closed; and 404 not_found for a community the caller may not see, also after a ban.")]
    [ProducesResponseType<JoinCommunityResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> JoinCommunityAsync(Guid communityId, CancellationToken cancellationToken) =>
        this.Answer(await joinCommunityHandler.HandleAsync(communityId, cancellationToken),
            status => Ok(new JoinCommunityResponse(status)));

    /// <summary>Leaves a community.</summary>
    [HttpPost("{communityId:guid}/leave", Name = "LeaveCommunity")]
    [EndpointSummary("Leave a community, take back a request or refuse an invitation. Requires discovery:use.")]
    [EndpointDescription("No reason is needed. An owner who is its only member closes the community with it. Leaving again gives the same answer. Returns 409 owner_must_transfer for an owner while there are other members, and 404 not_found when the caller has nothing to do with it.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> LeaveCommunityAsync(Guid communityId, CancellationToken cancellationToken) =>
        this.Answer(await leaveCommunityHandler.HandleAsync(communityId, cancellationToken));

    /// <summary>Invites a connection.</summary>
    [HttpPost("{communityId:guid}/invitations", Name = "InviteToCommunity")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Invite one of your connections as the owner or an admin. Requires discovery:use.")]
    [EndpointDescription("The person accepts with join and refuses with leave. Inviting again while they have not answered gives the same answer. An invitation also lifts a ban. Returns 409 already_member; 409 request_already_waiting when they asked themselves; 409 already_invited for 30 days after they refused; 409 not_open before staff opened it, read_only while it has no owner or community_closed; 403 role_required for a caller who sees the community and is neither its owner nor an admin; and 404 not_found otherwise, also for a person who is no connection.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> InviteToCommunityAsync(Guid communityId, CommunityPersonRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await inviteToCommunityHandler.HandleAsync(communityId, request.UserId, cancellationToken));
    }

    /// <summary>Hands a community over.</summary>
    [HttpPost("{communityId:guid}/transfer", Name = "TransferCommunity")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Make one of the members the owner of your community. Requires discovery:use.")]
    [EndpointDescription("The person is told, and the caller stays as an admin. This cannot be undone by the caller. Returns 409 not_open before staff opened it, read_only while it has no owner or community_closed; 403 role_required for a caller who sees the community and does not own it, and 404 not_found otherwise, also for a person who is no member.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> TransferCommunityAsync(Guid communityId, CommunityPersonRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await transferCommunityHandler.HandleAsync(communityId, request.UserId, cancellationToken));
    }

    /// <summary>Lists the people of a community.</summary>
    [HttpGet("{communityId:guid}/members", Name = "ListCommunityMembers")]
    [EndpointSummary("List the members of a community. Requires discovery:use.")]
    [EndpointDescription("status: accepted, or for its owner and admins also pending, invited or banned. Only members may read it; everyone else sees the number in members. A person who does not appear in People has no username and photo. limit: 1–50, 20 by default. Send nextCursor back as cursor for the next page; it is null on the last one. A wrong value returns 400 invalid_input. Returns 403 role_required for a caller who sees the community and may not read this list, and 404 not_found otherwise.")]
    [ProducesResponseType<CommunityMemberListResponse>(StatusCodes.Status200OK, "application/json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> ListCommunityMembersAsync(Guid communityId, [FromQuery] string? status, [FromQuery] string? cursor, [FromQuery] int? limit,
        CancellationToken cancellationToken) =>
        this.Answer(await listCommunityMembersHandler.HandleAsync(communityId, status, cursor, limit,
            cancellationToken), page => Ok(CommunityMemberListResponse.From(page)));

    /// <summary>Accepts a request.</summary>
    [HttpPost("{communityId:guid}/members/{userId:guid}/accept", Name = "AcceptCommunityMember")]
    [EndpointSummary("Accept a request to join as the owner or an admin. Requires discovery:use.")]
    [EndpointDescription("The person is told. Accepting again gives the same answer. Returns 409 request_closed when the request does not wait any more; 409 not_open before staff opened it, read_only while it has no owner or community_closed; 403 role_required for a caller who sees the community and is neither its owner nor an admin; and 404 not_found otherwise, also for a person who did not ask.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> AcceptCommunityMemberAsync(Guid communityId, Guid userId,
        CancellationToken cancellationToken) =>
        this.Answer(await acceptCommunityMemberHandler.HandleAsync(communityId, userId, cancellationToken));

    /// <summary>Declines a request.</summary>
    [HttpPost("{communityId:guid}/members/{userId:guid}/decline", Name = "DeclineCommunityMember")]
    [EndpointSummary("Decline a request to join as the owner or an admin. Requires discovery:use.")]
    [EndpointDescription("The person is not told, sees it in the community, and can ask again after 30 days. Declining again gives the same answer. Returns the same problems as accepting.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> DeclineCommunityMemberAsync(Guid communityId, Guid userId,
        CancellationToken cancellationToken) =>
        this.Answer(await declineCommunityMemberHandler.HandleAsync(communityId, userId, cancellationToken));

    /// <summary>Takes a person out.</summary>
    [HttpPost("{communityId:guid}/members/{userId:guid}/remove", Name = "RemoveCommunityMember")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Remove a member, or take back an invitation. Requires discovery:use.")]
    [EndpointDescription("The person loses access at once and is not told. Without ban they can ask to come back, and an admin has to accept it. With ban the community does not exist for them any more, until somebody invites them. An owner can remove anyone, an admin only members and moderators. Removing again gives the same answer. Returns 409 request_closed for a person who neither takes part nor is invited, unless ban is true; 409 not_open before staff opened it, read_only while it has no owner or community_closed; 403 role_required for a caller who sees the community and is neither its owner nor an admin; and 404 not_found otherwise, also for a person who never had to do with it.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> RemoveCommunityMemberAsync(Guid communityId, Guid userId, RemoveCommunityMemberRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await removeCommunityMemberHandler.HandleAsync(communityId, userId, request.Ban,
            cancellationToken));
    }

    /// <summary>Changes the role of a member.</summary>
    [HttpPut("{communityId:guid}/members/{userId:guid}/role", Name = "ChangeCommunityRole")]
    [Consumes("application/json")]
    [RequestSizeLimit(1024)]
    [EndpointSummary("Give a member another role as the owner. Requires discovery:use.")]
    [EndpointDescription("role: member, moderator or admin. The person is told. Setting the same role again changes nothing. Returns 400 invalid_input for another role; 409 owner_must_transfer for the owner, who hands the community over instead; 409 not_open before staff opened it, read_only while it has no owner or community_closed; 403 role_required for a caller who sees the community and does not own it, and 404 not_found otherwise, also for a person who is no member.")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> ChangeCommunityRoleAsync(Guid communityId, Guid userId, ChangeCommunityRoleRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return this.Answer(await changeCommunityRoleHandler.HandleAsync(communityId, userId, request.Role,
            cancellationToken));
    }
}
