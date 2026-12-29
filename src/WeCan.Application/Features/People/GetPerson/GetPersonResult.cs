using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.People.VisiblePeople;

namespace WeCan.Application.Features.People.GetPerson;

/// <summary>The outcome of opening a profile. Contains no HTTP types.</summary>
public abstract record GetPersonResult
{
    private GetPersonResult() { }

    /// <summary>The profile, as others see it.</summary>
    /// <param name="Person">The profile.</param>
    /// <param name="Request">The request of this person that waits for the caller's answer, or null.</param>
    public sealed record Found(PersonProfile Person, ReceivedRequest? Request) : GetPersonResult;

    /// <summary>
    /// People is switched off, or the caller cannot see this person. The reason is never told apart.
    /// </summary>
    public sealed record NotFound : GetPersonResult;

    /// <summary>The caller has to finish their own setup first.</summary>
    /// <param name="Missing">Codes of the fields that are still empty.</param>
    public sealed record Incomplete(IReadOnlyList<string> Missing) : GetPersonResult;

    /// <summary>The caller opened too many profiles.</summary>
    /// <param name="RetryAfter">How long until the next one opens.</param>
    public sealed record LimitReached(TimeSpan RetryAfter) : GetPersonResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : GetPersonResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : GetPersonResult;
}
