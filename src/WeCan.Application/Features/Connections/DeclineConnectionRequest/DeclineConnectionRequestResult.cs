namespace WeCan.Application.Features.Connections.DeclineConnectionRequest;

/// <summary>The outcome of declining a request. Contains no HTTP types.</summary>
public abstract record DeclineConnectionRequestResult
{
    private DeclineConnectionRequestResult() { }

    /// <summary>The request is declined, now or already.</summary>
    public sealed record Declined : DeclineConnectionRequestResult;

    /// <summary>The request was answered otherwise, cancelled or expired. Nothing changed.</summary>
    public sealed record Closed : DeclineConnectionRequestResult;

    /// <summary>The caller has no such request. Nothing changed.</summary>
    public sealed record NotFound : DeclineConnectionRequestResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : DeclineConnectionRequestResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : DeclineConnectionRequestResult;
}
