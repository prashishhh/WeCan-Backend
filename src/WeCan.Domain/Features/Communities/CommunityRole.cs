namespace WeCan.Domain.Features.Communities;

/// <summary>What a member may do, from the least to the most. Values match <c>community_members.role</c> and are never renumbered.</summary>
public enum CommunityRole
{
    /// <summary>Takes part.</summary>
    Member = 1,

    /// <summary>Also takes posts down.</summary>
    Moderator = 2,

    /// <summary>Also edits the details, answers requests, invites and removes people.</summary>
    Admin = 3,

    /// <summary>Also gives roles, hands the community over and closes it. There is at most one.</summary>
    Owner = 4
}
