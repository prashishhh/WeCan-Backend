using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;

namespace WeCan.Application.Features.Moderation.WaitingList;

/// <summary>Everything that waits for staff, in one list, on the moderation role.</summary>
public interface IWaitingList
{
    /// <summary>The first items of the list: the critical ones first, then the urgent ones, then by how long they wait.</summary>
    /// <param name="staffId">Who asks. What this person may not decide about is only counted.</param>
    /// <param name="most">The most items to return.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    Task<WaitingWork> ListAsync(Guid staffId, int most, CancellationToken cancellationToken);
}

/// <summary>The start of the waiting list.</summary>
/// <param name="Items">The items to work on, in order.</param>
/// <param name="Waiting">How many items this person can work on in all.</param>
/// <param name="ForOthers">How many items somebody else has to take, without saying which.</param>
public sealed record WaitingWork(IReadOnlyList<WaitingItem> Items, int Waiting, int ForOthers);

/// <summary>One thing that waits.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="ItemId">The case, photo, check, community or place.</param>
/// <param name="Target">The kind of record that was reported.</param>
/// <param name="SubjectId">The person it is about, or null for a place.</param>
/// <param name="Username">Their username, or null once the account is deleted.</param>
/// <param name="IsCritical">Whether somebody may be in danger now. It comes before everything else.</param>
/// <param name="UrgentSince">Since when it comes before everything that is not urgent, or null.</param>
/// <param name="Since">Since when it waits.</param>
public sealed record WaitingItem(QueueItemKind Kind, Guid ItemId, ReportTarget? Target, Guid? SubjectId,
    string? Username, bool IsCritical, DateTimeOffset? UrgentSince, DateTimeOffset Since)
{
    /// <summary>The stable code of the kind.</summary>
    public string KindCode => ModerationRules.Code(Kind);

    /// <summary>The stable code of the reported record, or null.</summary>
    public string? TargetCode => Target is { } target ? ReportCodes.Code(target) : null;

    /// <summary>Until when it should be handled, or looked at when it is urgent (decisions C22 and C43).</summary>
    public DateTimeOffset DueAt => ModerationRules.DueAt(Since, UrgentSince);
}
