namespace WeCan.Application.Features.Users.ChangeDisplayName;

/// <summary>The outcome of a display name change. Contains no HTTP types.</summary>
public abstract record ChangeDisplayNameResult
{
    private ChangeDisplayNameResult() { }

    /// <summary>The display name is saved; it may next change at the given time (null: now).</summary>
    public sealed record Changed(string DisplayName, DateTimeOffset? NextChangeAt) : ChangeDisplayNameResult;

    /// <summary>The name breaks the display name rules. Nothing changed.</summary>
    public sealed record Invalid : ChangeDisplayNameResult;

    /// <summary>The display name changed less than 14 days ago. Nothing changed.</summary>
    public sealed record TooSoon(DateTimeOffset NextChangeAt) : ChangeDisplayNameResult;

    /// <summary>
    /// The name holds a banned word, looks like WeCan's own team, or was refused by staff before. Nothing changed.
    /// </summary>
    public sealed record NotAllowed : ChangeDisplayNameResult;

    /// <summary>The caller is not an active WeCan account. Nothing changed.</summary>
    public sealed record Forbidden : ChangeDisplayNameResult;
}
