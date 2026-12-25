namespace WeCan.Domain.Features.Communities;

/// <summary>Who finds a community. Values match <c>communities.visibility</c> and are never renumbered.</summary>
public enum CommunityVisibility
{
    /// <summary>Everyone finds it and can read it.</summary>
    Public = 1,

    /// <summary>Everyone finds it. Only members see its people and posts.</summary>
    Private = 2,

    /// <summary>It is never listed. Only members and invited people see it.</summary>
    InviteOnly = 3
}
