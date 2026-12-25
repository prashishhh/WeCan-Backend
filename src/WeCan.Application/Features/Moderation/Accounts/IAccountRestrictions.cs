using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Moderation.Accounts;

/// <summary>Warnings, required new names, suspensions and bans, on the moderation role.</summary>
/// <remarks>
/// A suspension or ban signs out every device and hides the profile in the same transaction. The database keeps an
/// account under a restriction from becoming active by any other way, such as keeping it after a deletion request.
/// </remarks>
public interface IAccountRestrictions
{
    /// <summary>Warns a person inside the app.</summary>
    Task<DecisionOutcome> WarnAsync(AccountAction action, CancellationToken cancellationToken);

    /// <summary>
    /// Takes a name away, tells the person, and lets them choose a new one without the usual wait.
    /// </summary>
    Task<DecisionOutcome> RequireNewNameAsync(AccountAction action, NameKind kind, CancellationToken cancellationToken);

    /// <summary>Suspends an account until a time.</summary>
    Task<DecisionOutcome> SuspendAsync(AccountAction action, DateTimeOffset endsAt,
        CancellationToken cancellationToken);

    /// <summary>Bans an account. A suspension in force ends with it.</summary>
    Task<DecisionOutcome> BanAsync(AccountAction action, CancellationToken cancellationToken);

    /// <summary>Ends a suspension early, or takes a ban back.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="mayEndBan">Whether the decider may take a ban back.</param>
    /// <param name="decision">Who decides and why.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    Task<DecisionOutcome> LiftAsync(Guid userId, bool mayEndBan, StaffDecision decision,
        CancellationToken cancellationToken);

    /// <summary>Ends the suspensions whose time has come, and returns the people to tell.</summary>
    Task<IReadOnlyList<EndedSuspension>> EndDueAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>A warning, suspension or ban.</summary>
/// <param name="UserId">The account.</param>
/// <param name="CaseId">The case it answers, or null. An open one is closed with it.</param>
/// <param name="Rule">The broken rule, which the person is told.</param>
/// <param name="Decision">Who decides and why.</param>
public sealed record AccountAction(Guid UserId, Guid? CaseId, ReportReason Rule, StaffDecision Decision);

/// <summary>A suspension that ended by itself.</summary>
/// <param name="UserId">The account.</param>
/// <param name="Email">Its confirmed address, or null when there is none or the account is not active now.</param>
public sealed record EndedSuspension(Guid UserId, string? Email);
