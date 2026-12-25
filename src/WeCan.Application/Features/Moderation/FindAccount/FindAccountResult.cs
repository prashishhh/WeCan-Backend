using WeCan.Application.Features.Moderation.Accounts;

namespace WeCan.Application.Features.Moderation.FindAccount;

/// <summary>The outcome of searching an account. Contains no HTTP types.</summary>
public abstract record FindAccountResult
{
    private FindAccountResult() { }

    /// <summary>The account, or null when nothing matches.</summary>
    public sealed record Searched(FoundAccount? Account) : FindAccountResult;

    /// <summary>The text is no username, email address or phone number.</summary>
    public sealed record Invalid : FindAccountResult;

    /// <summary>The caller is not on the team.</summary>
    public sealed record Forbidden : FindAccountResult;
}
