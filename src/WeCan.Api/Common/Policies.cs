namespace WeCan.Api.Common;

internal static class Policies
{
    /// <summary>Only an active registration credential may access its draft.</summary>
    public const string EditRegistration = "registration:edit";
    public const string ReadOwnProfile = "profile:read";

    /// <summary>A WeCan access token may list and sign out the devices of its own account.</summary>
    public const string ManageOwnSessions = "sessions:manage";

    /// <summary>A WeCan access token may list and remove the Google and Apple sign-ins of its own account.</summary>
    public const string ManageOwnSignInMethods = "sign-in-methods:manage";

    /// <summary>A WeCan access token may delete its own account.</summary>
    public const string DeleteOwnAccount = "account:delete";

    /// <summary>A WeCan access token may deactivate its own account.</summary>
    public const string DeactivateOwnAccount = "account:deactivate";

    /// <summary>A WeCan access token may change the display name and username of its own account.</summary>
    public const string EditOwnProfile = "profile:edit";

    /// <summary>A WeCan access token may use Discovery as its own account, starting with its own profile.</summary>
    public const string UseDiscovery = "discovery:use";

    /// <summary>A WeCan access token may read and write in its own account's chats and hold the live connection.</summary>
    public const string UseChat = "chat:use";

    /// <summary>A WeCan access token may manage its own account's fitness band and what the band brought.</summary>
    public const string UseBand = "band:use";

    /// <summary>A live staff session may do the daily work of the dashboard. No token of the app ever has this.</summary>
    public const string WorkAsStaff = "staff:work";

    /// <summary>A live staff session of a manager may also ban, manage the team and read the record.</summary>
    public const string ManageStaff = "staff:manage";
}
