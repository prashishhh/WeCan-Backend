namespace WeCan.Domain.Features.Communities;

/// <summary>How people become members. Values match <c>communities.joining</c> and are never renumbered.</summary>
public enum CommunityJoining
{
    /// <summary>Anyone who sees it joins at once.</summary>
    Open = 1,

    /// <summary>The owner or an admin answers each request.</summary>
    Approval = 2
}
