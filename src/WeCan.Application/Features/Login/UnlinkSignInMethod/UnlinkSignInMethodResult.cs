namespace WeCan.Application.Features.Login.UnlinkSignInMethod;

/// <summary>The outcome of removing a provider link.</summary>
public abstract record UnlinkSignInMethodResult
{
    private UnlinkSignInMethodResult() { }

    /// <summary>The link was removed.</summary>
    public sealed record Unlinked : UnlinkSignInMethodResult;

    /// <summary>The account has no link to that provider, or the name is not a provider.</summary>
    public sealed record NotLinked : UnlinkSignInMethodResult;

    /// <summary>The link is the account's only way to sign in, so it stays.</summary>
    public sealed record LastMethod : UnlinkSignInMethodResult;

    /// <summary>The calling session signed in more than ten minutes ago. Signing in again allows the change.</summary>
    public sealed record RecentSignInRequired : UnlinkSignInMethodResult;

    /// <summary>The caller has no WeCan account token, the session has ended, or the account is not active.</summary>
    public sealed record Forbidden : UnlinkSignInMethodResult;
}
