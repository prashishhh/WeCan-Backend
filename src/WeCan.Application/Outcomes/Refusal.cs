using WeCan.Application.Features.Profiles.DiscoveryProfiles;
using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Outcomes;

/// <summary>Why an operation did nothing. The plans, groups and listings of Discovery share these reasons.</summary>
public abstract record Refusal
{
    private Refusal() { }

    /// <summary>The request does not come from a WeCan account.</summary>
    public sealed record Forbidden : Refusal;

    /// <summary>The account may not use Discovery.</summary>
    public sealed record NotEligible : Refusal;

    /// <summary>
    /// The record does not exist for this caller. It may be private, hidden, blocked or belong to a feature that is
    /// switched off, and the answer never tells these apart.
    /// </summary>
    public sealed record NotFound : Refusal;

    /// <summary>The caller sees the group, but their role in it does not allow this.</summary>
    public sealed record RoleRequired : Refusal;

    /// <summary>A value breaks its rules.</summary>
    /// <param name="Field">The field, as the contract names it, or null when the request has only one.</param>
    public sealed record Invalid(string? Field = null) : Refusal;

    /// <summary>A public text holds a phone number, an email address or a link.</summary>
    /// <param name="Field">The field, as the contract names it.</param>
    public sealed record ContactDetails(string Field) : Refusal;

    /// <summary>A public text holds a banned word (decision C23).</summary>
    /// <param name="Field">The field, as the contract names it.</param>
    public sealed record TextNotAllowed(string Field) : Refusal;

    /// <summary>The caller has not finished their setup (decision C5).</summary>
    /// <param name="Missing">What is missing, in the order the app asks for it.</param>
    public sealed record Incomplete(IReadOnlyList<ProfileField> Missing) : Refusal
    {
        /// <summary>The stable codes of <see cref="Missing"/>.</summary>
        public IReadOnlyList<string> MissingCodes => ProfileFieldCodes.Codes(Missing);
    }

    /// <summary>The caller used up a daily limit.</summary>
    /// <param name="RetryAfter">How long until the next attempt is accepted.</param>
    public sealed record LimitReached(TimeSpan RetryAfter) : Refusal;

    /// <summary>The state of the record does not allow it.</summary>
    /// <param name="Code">The stable code of the reason. Each feature lists its own.</param>
    public sealed record Conflict(string Code) : Refusal;

    /// <summary>Something the operation needs has not been set up by an operator yet.</summary>
    /// <param name="Code">The stable code of the reason.</param>
    public sealed record Unavailable(string Code) : Refusal;
}
