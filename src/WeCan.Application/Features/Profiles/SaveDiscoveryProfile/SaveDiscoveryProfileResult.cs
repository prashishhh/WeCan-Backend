using WeCan.Application.Features.Profiles.DiscoveryProfiles;

namespace WeCan.Application.Features.Profiles.SaveDiscoveryProfile;

/// <summary>The outcome of saving the caller's Discovery profile. Contains no HTTP types.</summary>
public abstract record SaveDiscoveryProfileResult
{
    private SaveDiscoveryProfileResult() { }

    /// <summary>The answers were saved.</summary>
    public sealed record Saved(DiscoveryProfileView Profile) : SaveDiscoveryProfileResult;

    /// <summary>The intents repeat a value or hold an unknown one. Nothing changed.</summary>
    public sealed record InvalidIntents : SaveDiscoveryProfileResult;

    /// <summary>There are more than ten interests, a repeat, or one that is not on the list. Nothing changed.</summary>
    public sealed record InvalidInterests : SaveDiscoveryProfileResult;

    /// <summary>The area is not a city or municipality on the list. Nothing changed.</summary>
    public sealed record InvalidArea : SaveDiscoveryProfileResult;

    /// <summary>The bio is too short, too long or holds invisible characters. Nothing changed.</summary>
    public sealed record InvalidBio : SaveDiscoveryProfileResult;

    /// <summary>The bio holds a phone number, an email address or a link. Nothing changed.</summary>
    public sealed record ContactDetails : SaveDiscoveryProfileResult;

    /// <summary>The bio holds a banned word. Nothing changed.</summary>
    public sealed record TextNotAllowed : SaveDiscoveryProfileResult;

    /// <summary>There are more than five languages, a repeat, or one that is not on the list. Nothing changed.</summary>
    public sealed record InvalidLanguages : SaveDiscoveryProfileResult;

    /// <summary>The profile is visible and required fields would be empty. Nothing changed.</summary>
    public sealed record Incomplete(IReadOnlyList<string> Missing) : SaveDiscoveryProfileResult;

    /// <summary>The account is not active, has no birth date or is under 18. Nothing changed.</summary>
    public sealed record NotEligible : SaveDiscoveryProfileResult;

    /// <summary>The caller is not a WeCan account. Nothing changed.</summary>
    public sealed record Forbidden : SaveDiscoveryProfileResult;
}
