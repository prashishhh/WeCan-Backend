namespace WeCan.Application.Features.Connections.CancelConnectionRequest;

/// <summary>The outcome of taking back a request. Contains no HTTP types.</summary>
public abstract record CancelConnectionRequestResult
{
    private CancelConnectionRequestResult() { }

    /// <summary>The request is taken back, now or already.</summary>
    public sealed record Cancelled : CancelConnectionRequestResult;

    /// <summary>The request was answered otherwise, cancelled or expired. Nothing changed.</summary>
    public sealed record Closed : CancelConnectionRequestResult;

    /// <summary>The caller has no such request. Nothing changed.</summary>
    public sealed record NotFound : CancelConnectionRequestResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : CancelConnectionRequestResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : CancelConnectionRequestResult;
}
