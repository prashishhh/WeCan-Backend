using WeCan.Api.Features.Profiles;
using WeCan.Application.Features.Activities.Members;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Activities.ListActivityMembers;

/// <summary>One page of the people of an activity.</summary>
/// <param name="Items">The newest first. The host is not among them.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record ActivityMemberListResponse(IReadOnlyList<ActivityMemberResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static ActivityMemberListResponse From(Page<ActivityMember> page) => new(
        [.. page.Items.Select(item => new ActivityMemberResponse(GroupPersonResponse.From(item.Person), item.StateCode,
            item.Since))],
        page.Next?.Encode());
}

/// <summary>One person of an activity.</summary>
/// <param name="Person">Who it is.</param>
/// <param name="Status">accepted, pending or invited.</param>
/// <param name="Since">When they joined, asked or were invited, in UTC.</param>
public sealed record ActivityMemberResponse(GroupPersonResponse Person, string Status, DateTimeOffset Since);
