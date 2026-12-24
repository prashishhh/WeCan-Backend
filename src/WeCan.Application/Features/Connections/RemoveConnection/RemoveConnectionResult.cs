namespace WeCan.Application.Features.Connections.RemoveConnection;

/// <summary>The outcome of ending a connection. Contains no HTTP types.</summary>
public abstract record RemoveConnectionResult
{
    private RemoveConnectionResult() { }

    /// <summary>The two people are not connected any more, now or already.</summary>
    public sealed record Removed : RemoveConnectionResult;

    /// <summary>The caller has no such connection. Nothing changed.</summary>
    public sealed record NotFound : RemoveConnectionResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : RemoveConnectionResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : RemoveConnectionResult;
}
