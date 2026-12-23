namespace WeCan.Application.Features.Users.DeactivateAccount;

/// <summary>The outcome of a deactivation request. Contains no HTTP types.</summary>
public abstract record DeactivateAccountResult
{
    private DeactivateAccountResult() { }

    /// <summary>The account is deactivated and every device, the calling one included, is signed out.</summary>
    public sealed record Deactivated : DeactivateAccountResult;

    /// <summary>The calling device signed in too long ago and must sign in again first. Nothing changed.</summary>
    public sealed record RecentSignInRequired : DeactivateAccountResult;

    /// <summary>
    /// The caller is not a WeCan account, the account is not active or the session has ended. Nothing changed.
    /// </summary>
    public sealed record Forbidden : DeactivateAccountResult;
}
