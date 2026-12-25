namespace WeCan.Application.Features.Users.GetAccountNames;

/// <summary>The outcome of reading the caller's names. Contains no HTTP types.</summary>
public abstract record GetAccountNamesResult
{
    private GetAccountNamesResult() { }

    /// <summary>
    /// The account's names, and when each may next change; a null time means it may change now. A required
    /// name is one that staff refused and the person has not replaced yet.
    /// </summary>
    public sealed record Found(string DisplayName, string Username, DateTimeOffset? DisplayNameChangeableAt,
        DateTimeOffset? UsernameChangeableAt, bool DisplayNameRequired, bool UsernameRequired) : GetAccountNamesResult;

    /// <summary>The caller is not an active WeCan account.</summary>
    public sealed record Forbidden : GetAccountNamesResult;
}
