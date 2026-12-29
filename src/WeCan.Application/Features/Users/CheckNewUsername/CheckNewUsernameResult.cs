namespace WeCan.Application.Features.Users.CheckNewUsername;

/// <summary>The outcome of asking whether the caller could take a username. Contains no HTTP types.</summary>
public abstract record CheckNewUsernameResult
{
    private CheckNewUsernameResult() { }

    /// <summary>The username in the form it is stored, and whether it is free for the caller now.</summary>
    public sealed record Checked(string Username, bool Available) : CheckNewUsernameResult;

    /// <summary>The name breaks the username rules or is reserved.</summary>
    public sealed record Invalid : CheckNewUsernameResult;

    /// <summary>The name holds a banned word, looks like WeCan's own team, or was refused by staff before.</summary>
    public sealed record NotAllowed : CheckNewUsernameResult;

    /// <summary>The caller is not an active WeCan account.</summary>
    public sealed record Forbidden : CheckNewUsernameResult;
}
