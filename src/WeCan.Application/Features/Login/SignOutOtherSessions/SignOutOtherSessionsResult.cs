namespace WeCan.Application.Features.Login.SignOutOtherSessions;

/// <summary>The outcome of signing out the other devices.</summary>
public abstract record SignOutOtherSessionsResult
{
    private SignOutOtherSessionsResult() { }

    /// <summary>The other devices were signed out.</summary>
    /// <param name="Count">How many devices were signed out, possibly none.</param>
    public sealed record SignedOut(int Count) : SignOutOtherSessionsResult;

    /// <summary>The caller has no device session or the account is not active.</summary>
    public sealed record Forbidden : SignOutOtherSessionsResult;
}
