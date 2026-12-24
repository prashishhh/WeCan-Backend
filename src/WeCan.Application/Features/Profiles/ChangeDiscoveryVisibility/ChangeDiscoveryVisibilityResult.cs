namespace WeCan.Application.Features.Profiles.ChangeDiscoveryVisibility;

/// <summary>The outcome of turning the caller's visibility on or off. Contains no HTTP types.</summary>
public abstract record ChangeDiscoveryVisibilityResult
{
    private ChangeDiscoveryVisibilityResult() { }

    /// <summary>The profile has the wanted visibility.</summary>
    public sealed record Changed(bool Visible) : ChangeDiscoveryVisibilityResult;

    /// <summary>Appearing was asked for without naming the accepted document. Nothing changed.</summary>
    public sealed record ConsentRequired : ChangeDiscoveryVisibilityResult;

    /// <summary>Required fields are still empty. Nothing changed.</summary>
    public sealed record Incomplete(IReadOnlyList<string> Missing) : ChangeDiscoveryVisibilityResult;

    /// <summary>A newer document was published than the one accepted. Nothing changed.</summary>
    public sealed record ConsentOutdated : ChangeDiscoveryVisibilityResult;

    /// <summary>No discovery document is published. Nothing changed.</summary>
    public sealed record ConsentUnavailable : ChangeDiscoveryVisibilityResult;

    /// <summary>The account is not active, has no birth date or is under 18. Nothing changed.</summary>
    public sealed record NotEligible : ChangeDiscoveryVisibilityResult;

    /// <summary>The caller is not a WeCan account. Nothing changed.</summary>
    public sealed record Forbidden : ChangeDiscoveryVisibilityResult;
}
