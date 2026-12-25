namespace WeCan.Application.Features.Users.ChangeUsername;

/// <summary>The outcome of a username change. Contains no HTTP types.</summary>
public abstract record ChangeUsernameResult
{
    private ChangeUsernameResult() { }

    /// <summary>The username is saved; it may next change at the given time (null: now).</summary>
    public sealed record Changed(string Username, DateTimeOffset? NextChangeAt) : ChangeUsernameResult;

    /// <summary>The name breaks the username rules or is reserved. Nothing changed.</summary>
    public sealed record Invalid : ChangeUsernameResult;

    /// <summary>The username changed less than 30 days ago. Nothing changed.</summary>
    public sealed record TooSoon(DateTimeOffset NextChangeAt) : ChangeUsernameResult;

    /// <summary>Another account has the name, or it is held. Nothing changed.</summary>
    public sealed record Unavailable : ChangeUsernameResult;

    /// <summary>
    /// The name holds a banned word, looks like WeCan's own team, or was refused by staff before. Nothing changed.
    /// </summary>
    public sealed record NotAllowed : ChangeUsernameResult;

    /// <summary>The caller is not an active WeCan account. Nothing changed.</summary>
    public sealed record Forbidden : ChangeUsernameResult;
}
