namespace WeCan.Domain.Features.Activities;

/// <summary>The stable codes of activities outside the database.</summary>
public static class ActivityCodes
{
    /// <summary>The meeting place is shown to accepted members only, which is the default (decision C16).</summary>
    public const string PlaceForMembers = "members";

    /// <summary>The meeting place is shown to everyone who sees the activity.</summary>
    public const string PlaceForEveryone = "everyone";

    /// <summary>The way of joining with exactly this code, or null for any other text.</summary>
    public static ActivityJoining? ParseJoining(string? code) => code switch
    {
        "open" => ActivityJoining.Open,
        "approval" => ActivityJoining.Approval,
        _ => null
    };

    /// <summary>The visibility with exactly this code, or null for any other text.</summary>
    public static ActivityVisibility? ParseVisibility(string? code) => code switch
    {
        "public" => ActivityVisibility.Public,
        "invite_only" => ActivityVisibility.InviteOnly,
        "community" => ActivityVisibility.Community,
        _ => null
    };

    /// <summary>Whether everyone sees the meeting place, or null for an unknown text.</summary>
    public static bool? ParsePlaceShownTo(string? code) => code switch
    {
        PlaceForMembers => false,
        PlaceForEveryone => true,
        _ => null
    };

    /// <summary>The state of members with exactly this code that a host can list, or null for any other text.</summary>
    public static ActivityMemberState? ParseListed(string? code) => code switch
    {
        "accepted" => ActivityMemberState.Accepted,
        "pending" => ActivityMemberState.Pending,
        "invited" => ActivityMemberState.Invited,
        _ => null
    };

    /// <summary>The stable code of a way of joining.</summary>
    public static string Code(ActivityJoining joining) => joining switch
    {
        ActivityJoining.Open => "open",
        ActivityJoining.Approval => "approval",
        _ => throw new ArgumentOutOfRangeException(nameof(joining), joining, "Unknown way of joining.")
    };

    /// <summary>The stable code of a visibility.</summary>
    public static string Code(ActivityVisibility visibility) => visibility switch
    {
        ActivityVisibility.Public => "public",
        ActivityVisibility.InviteOnly => "invite_only",
        ActivityVisibility.Community => "community",
        _ => throw new ArgumentOutOfRangeException(nameof(visibility), visibility, "Unknown visibility.")
    };

    /// <summary>The stable code of an activity's state.</summary>
    public static string Code(ActivityState state) => state switch
    {
        ActivityState.Draft => "draft",
        ActivityState.Published => "published",
        ActivityState.Completed => "completed",
        ActivityState.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown activity state.")
    };

    /// <summary>The stable code of how a person stands to an activity.</summary>
    public static string Code(ActivityMemberState state) => state switch
    {
        ActivityMemberState.Pending => "pending",
        ActivityMemberState.Accepted => "accepted",
        ActivityMemberState.Declined => "declined",
        ActivityMemberState.Withdrawn => "withdrawn",
        ActivityMemberState.Removed => "removed",
        ActivityMemberState.Invited => "invited",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown member state.")
    };
}
