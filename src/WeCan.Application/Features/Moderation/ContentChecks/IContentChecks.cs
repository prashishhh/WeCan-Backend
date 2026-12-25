using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Domain.Features.Safety;

namespace WeCan.Application.Features.Moderation.ContentChecks;

/// <summary>
/// The check of content before others see it: every community (decision C18), the first event of an organizer (decision
/// C17), every listing (decision C20), and every material change of what is public already (decision C47). The owning
/// feature sends a copy, and learns the decision through the database in the same transaction.
/// </summary>
public interface IContentChecks
{
    /// <summary>Something that waits for its check, or null when nothing does or somebody else has to look at it.</summary>
    Task<ContentCheck?> FindAsync(Guid staffId, Guid checkId, CancellationToken cancellationToken);

    /// <summary>
    /// Opens the content to others, or gives it back to its owner with the reason, and tells them. An approved change
    /// replaces what others see, and a refused one leaves it. A change that was replaced meanwhile is not found.
    /// </summary>
    /// <param name="checkId">The check.</param>
    /// <param name="approve">Whether it opens.</param>
    /// <param name="decision">Who and when. The reason of a refusal is what the owner reads.</param>
    /// <param name="cancellationToken">Cancels the decision before it commits.</param>
    Task<DecisionOutcome> DecideAsync(Guid checkId, bool approve, StaffDecision decision,
        CancellationToken cancellationToken);

    /// <summary>Removes checks that were decided before a moment, with their copies. Returns their number.</summary>
    Task<int> RemoveDecidedAsync(DateTimeOffset decidedBefore, CancellationToken cancellationToken);
}

/// <summary>Content to check.</summary>
/// <param name="Id">The check.</param>
/// <param name="Target">What it is.</param>
/// <param name="TargetId">The record.</param>
/// <param name="Owner">Whose it is.</param>
/// <param name="Content">What they sent.</param>
/// <param name="SentAt">Since when it waits.</param>
/// <param name="Refused">How often the same record was refused before.</param>
/// <param name="Current">What others see until the decision, when this is a change, otherwise null.</param>
public sealed record ContentCheck(Guid Id, ReportTarget Target, Guid TargetId, ReviewedPerson Owner,
    CheckedContent Content, DateTimeOffset SentAt, int Refused, CheckedContent? Current)
{
    /// <summary>The stable code of what it is.</summary>
    public string TargetCode => ReportCodes.Code(Target);
}

/// <summary>
/// The copied content. Which members are set depends on what it is. The names match the members that the owning feature
/// writes.
/// </summary>
/// <param name="Title">Its name or title.</param>
/// <param name="Description">Its description.</param>
/// <param name="Rules">The rules of a community.</param>
/// <param name="Category">The English name of its category.</param>
/// <param name="Scope">The code of whom a community is for.</param>
/// <param name="Area">The English name of its city or municipality with the district, or empty.</param>
/// <param name="Visibility">The code of who finds it.</param>
/// <param name="Joining">The code of how people join.</param>
/// <param name="StartsAt">The start of an event, in UTC.</param>
/// <param name="EndsAt">Its end, in UTC.</param>
/// <param name="TimeZone">The time zone it is shown in.</param>
/// <param name="Venue">Where it takes place.</param>
/// <param name="Place">The listed place that the venue names, or null for an address that nobody verified.</param>
/// <param name="OnlineLink">The link that registered people get.</param>
/// <param name="Capacity">How many people can register.</param>
/// <param name="WorkArrangement">The code of where the people of a listing work together.</param>
/// <param name="Skills">The English names of the skills that a listing looks for.</param>
/// <param name="ClosesAt">When a listing closes, in UTC, or null for the usual time.</param>
public sealed record CheckedContent(string Title, string Description, string? Rules, string? Category, string? Scope,
    string? Area, string? Visibility, string? Joining, DateTimeOffset? StartsAt, DateTimeOffset? EndsAt,
    string? TimeZone, string? Venue, string? Place, string? OnlineLink, int? Capacity, string? WorkArrangement,
    IReadOnlyList<string>? Skills, DateTimeOffset? ClosesAt);
