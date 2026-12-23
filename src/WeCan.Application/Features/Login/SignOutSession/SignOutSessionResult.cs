namespace WeCan.Application.Features.Login.SignOutSession;

/// <summary>The outcome of signing out one device.</summary>
public abstract record SignOutSessionResult
{
    private SignOutSessionResult() { }

    /// <summary>The device was signed out and its tokens revoked.</summary>
    public sealed record SignedOut : SignOutSessionResult;

    /// <summary>No live session of the caller's account has that identifier.</summary>
    public sealed record NotFound : SignOutSessionResult;

    /// <summary>The caller has no device session or the account is not active.</summary>
    public sealed record Forbidden : SignOutSessionResult;
}
