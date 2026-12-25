namespace WeCan.Domain.Features.Communities;

/// <summary>The stable codes of communities outside the database.</summary>
public static class CommunityCodes
{
    /// <summary>The scope with exactly this code, or null for any other text.</summary>
    public static CommunityScope? ParseScope(string? code) => code switch
    {
        "local" => CommunityScope.Local,
        "regional" => CommunityScope.Regional,
        "global" => CommunityScope.Global,
        _ => null
    };

    /// <summary>The visibility with exactly this code, or null for any other text.</summary>
    public static CommunityVisibility? ParseVisibility(string? code) => code switch
    {
        "public" => CommunityVisibility.Public,
        "private" => CommunityVisibility.Private,
        "invite_only" => CommunityVisibility.InviteOnly,
        _ => null
    };

    /// <summary>The way of joining with exactly this code, or null for any other text.</summary>
    public static CommunityJoining? ParseJoining(string? code) => code switch
    {
        "open" => CommunityJoining.Open,
        "approval" => CommunityJoining.Approval,
        _ => null
    };

    /// <summary>The role with exactly this code that an owner can give, or null for any other text. A community is handed over instead.</summary>
    public static CommunityRole? ParseGivenRole(string? code) => code switch
    {
        "member" => CommunityRole.Member,
        "moderator" => CommunityRole.Moderator,
        "admin" => CommunityRole.Admin,
        _ => null
    };

    /// <summary>The state of members with exactly this code that can be listed, or null for any other text.</summary>
    public static CommunityMemberState? ParseListed(string? code) => code switch
    {
        "accepted" => CommunityMemberState.Accepted,
        "pending" => CommunityMemberState.Pending,
        "invited" => CommunityMemberState.Invited,
        "banned" => CommunityMemberState.Banned,
        _ => null
    };

    /// <summary>The stable code of a community state.</summary>
    public static string Code(CommunityState state) => state switch
    {
        CommunityState.Draft => "draft",
        CommunityState.Waiting => "waiting_for_check",
        CommunityState.Active => "active",
        CommunityState.ReadOnly => "read_only",
        CommunityState.Closed => "closed",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown community state.")
    };

    /// <summary>The stable code of a scope.</summary>
    public static string Code(CommunityScope scope) => scope switch
    {
        CommunityScope.Local => "local",
        CommunityScope.Regional => "regional",
        CommunityScope.Global => "global",
        _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Unknown scope.")
    };

    /// <summary>The stable code of a visibility.</summary>
    public static string Code(CommunityVisibility visibility) => visibility switch
    {
        CommunityVisibility.Public => "public",
        CommunityVisibility.Private => "private",
        CommunityVisibility.InviteOnly => "invite_only",
        _ => throw new ArgumentOutOfRangeException(nameof(visibility), visibility, "Unknown visibility.")
    };

    /// <summary>The stable code of a way of joining.</summary>
    public static string Code(CommunityJoining joining) => joining switch
    {
        CommunityJoining.Open => "open",
        CommunityJoining.Approval => "approval",
        _ => throw new ArgumentOutOfRangeException(nameof(joining), joining, "Unknown way of joining.")
    };

    /// <summary>The stable code of a role.</summary>
    public static string Code(CommunityRole role) => role switch
    {
        CommunityRole.Member => "member",
        CommunityRole.Moderator => "moderator",
        CommunityRole.Admin => "admin",
        CommunityRole.Owner => "owner",
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown role.")
    };

    /// <summary>The stable code of a member state.</summary>
    public static string Code(CommunityMemberState state) => state switch
    {
        CommunityMemberState.Pending => "pending",
        CommunityMemberState.Accepted => "accepted",
        CommunityMemberState.Declined => "declined",
        CommunityMemberState.Left => "left",
        CommunityMemberState.Removed => "removed",
        CommunityMemberState.Banned => "banned",
        CommunityMemberState.Invited => "invited",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown member state.")
    };
}
