using WeCan.Application.Features.Moderation.ActionRecord;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Moderation.ListStaffActions;

/// <summary>The outcome of reading the record of staff actions. Contains no HTTP types.</summary>
public abstract record ListStaffActionsResult
{
    private ListStaffActionsResult() { }

    /// <summary>One page, the newest first.</summary>
    public sealed record Found(Page<RecordedAction> Page) : ListStaffActionsResult;

    /// <summary>The cursor or the limit is not valid.</summary>
    public sealed record Invalid : ListStaffActionsResult;

    /// <summary>The caller is not a manager.</summary>
    public sealed record Forbidden : ListStaffActionsResult;
}
