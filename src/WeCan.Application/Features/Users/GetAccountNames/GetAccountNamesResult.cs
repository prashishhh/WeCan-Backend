namespace WeCan.Application.Features.Users.GetAccountNames;

/// <summary>The outcome of reading the caller's names. Contains no HTTP types.</summary>
public abstract record GetAccountNamesResult
{
    private GetAccountNamesResult() { }

    /// <summary>
    /// The account's names, and when each may next change; a null time means it may change now.
    /// </summary>
    public sealed record Found(string DisplayName, string Username, DateTimeOffset? DisplayNameChangeableAt,
        DateTimeOffset? UsernameChangeableAt) : GetAccountNamesResult;

    /// <summary>The caller is not an active WeCan account.</summary>
    public sealed record Forbidden : GetAccountNamesResult;
}
