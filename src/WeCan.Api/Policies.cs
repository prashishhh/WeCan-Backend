namespace WeCan.Api;

internal static class Policies
{
    /// <summary>Only an active registration credential may access its draft.</summary>
    public const string EditRegistration = "registration:edit";
    public const string ReadOwnProfile = "profile:read";
}
