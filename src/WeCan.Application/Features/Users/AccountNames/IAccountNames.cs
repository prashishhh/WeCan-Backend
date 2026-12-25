namespace WeCan.Application.Features.Users.AccountNames;

/// <summary>
/// Reads and changes the display name and username of an active account. Each change runs in one transaction that
/// rechecks the account's status and the cooldown under the account's row lock.
/// </summary>
public interface IAccountNames
{
    /// <summary>The names of an active account and when each last changed, or null for any other account.</summary>
    Task<AccountNamesState?> ReadAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a display name already checked against the registration rules. The same name is not a change and starts
    /// no cooldown.
    /// </summary>
    Task<NameChange> ChangeDisplayNameAsync(Guid userId, string displayName, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// Claims a username already checked against the registration rules, and holds the one given up for 30 days. The
    /// same username, in any letter case, is not a change and starts no cooldown.
    /// </summary>
    Task<NameChange> ChangeUsernameAsync(Guid userId, string username, DateTimeOffset now,
        CancellationToken cancellationToken);
}

/// <summary>An active account's names, with the time of each name's last change (null before the first one).</summary>
/// <param name="DisplayName">The display name.</param>
/// <param name="Username">The username.</param>
/// <param name="DisplayNameChangedAt">When the person last changed the display name.</param>
/// <param name="UsernameChangedAt">When the person last changed the username.</param>
/// <param name="DisplayNameRequired">Whether staff required a new display name that is not chosen yet.</param>
/// <param name="UsernameRequired">Whether staff required a new username that is not chosen yet.</param>
public sealed record AccountNamesState(string DisplayName, string Username, DateTimeOffset? DisplayNameChangedAt,
    DateTimeOffset? UsernameChangedAt, bool DisplayNameRequired = false, bool UsernameRequired = false);

/// <summary>The outcome of one name change in the database.</summary>
public abstract record NameChange
{
    private NameChange() { }

    /// <summary>The name was saved now, or already had this value; the time of the last real change.</summary>
    public sealed record Saved(string Value, DateTimeOffset? ChangedAt) : NameChange;

    /// <summary>The last change was too recent; it may change again at the given time. Nothing changed.</summary>
    public sealed record TooSoon(DateTimeOffset NextChangeAt) : NameChange;

    /// <summary>Another account uses the username, or it is held after a rename or deletion. Nothing changed.</summary>
    public sealed record Taken : NameChange;

    /// <summary>Staff refused this name for this person before. Nothing changed.</summary>
    public sealed record NotAllowed : NameChange;

    /// <summary>The account is not active. Nothing changed.</summary>
    public sealed record Unavailable : NameChange;
}
