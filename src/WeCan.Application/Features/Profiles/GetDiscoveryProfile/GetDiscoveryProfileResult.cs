using WeCan.Application.Features.Profiles.DiscoveryProfiles;

namespace WeCan.Application.Features.Profiles.GetDiscoveryProfile;

/// <summary>The outcome of reading the caller's Discovery profile. Contains no HTTP types.</summary>
public abstract record GetDiscoveryProfileResult
{
    private GetDiscoveryProfileResult() { }

    /// <summary>The caller's profile, empty before the first save.</summary>
    public sealed record Found(DiscoveryProfileView Profile) : GetDiscoveryProfileResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : GetDiscoveryProfileResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : GetDiscoveryProfileResult;
}
