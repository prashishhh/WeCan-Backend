namespace WeCan.Domain.Features.Users;

/// <summary>
/// Rules for changing an account's names after registration (step 5C, registration requirements section 3): the
/// display name once every 14 days, the username once every 30 days, and a 30-day hold on the username given up.
/// </summary>
/// <remarks>
/// A cooldown starts at the last successful change, never at registration, so a new account may correct either name
/// at once. Saving the current value again, including a username that differs only in letter case, is not a change and
/// starts no cooldown. The rename hold is separate from the 90-day hold after a completed deletion.
/// </remarks>
public static class NameChangeRules
{
    /// <summary>The time that must pass after a display name change before the next one.</summary>
    public static readonly TimeSpan DisplayNameCooldown = TimeSpan.FromDays(14);

    /// <summary>The time that must pass after a username change before the next one.</summary>
    public static readonly TimeSpan UsernameCooldown = TimeSpan.FromDays(30);

    /// <summary>How long a username given up in a rename stays unavailable to everyone else.</summary>
    public static readonly TimeSpan RenamedUsernameHold = TimeSpan.FromDays(30);

    /// <summary>When the display name may next change, or null when it may change now.</summary>
    public static DateTimeOffset? NextDisplayNameChange(DateTimeOffset? lastChange, DateTimeOffset now) =>
        Next(lastChange, DisplayNameCooldown, now);

    /// <summary>When the username may next change, or null when it may change now.</summary>
    public static DateTimeOffset? NextUsernameChange(DateTimeOffset? lastChange, DateTimeOffset now) =>
        Next(lastChange, UsernameCooldown, now);

    /// <summary>When a username given up at the given time becomes available to others again.</summary>
    public static DateTimeOffset RenamedUsernameReleaseAt(DateTimeOffset changedAt) => changedAt + RenamedUsernameHold;

    /// <summary>The kind of name with this code, or null.</summary>
    public static NameKind? ParseKind(string? code) => code switch
    {
        "display_name" => NameKind.DisplayName,
        "username" => NameKind.Username,
        _ => null
    };

    private static DateTimeOffset? Next(DateTimeOffset? lastChange, TimeSpan cooldown, DateTimeOffset now) =>
        lastChange is { } last && last + cooldown > now ? last + cooldown : null;
}
