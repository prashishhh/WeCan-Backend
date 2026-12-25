using WeCan.Application.Features.Safety.Blocks;
using WeCan.Application.Paging;

namespace WeCan.Application.Features.Safety.ListBlocks;

/// <summary>The outcome of listing the people the caller blocked. Contains no HTTP types.</summary>
public abstract record ListBlocksResult
{
    private ListBlocksResult() { }

    /// <summary>One page of the list, the newest first.</summary>
    public sealed record Found(Page<BlockedPerson> Page) : ListBlocksResult;

    /// <summary>The cursor or the limit is not valid.</summary>
    public sealed record Invalid : ListBlocksResult;

    /// <summary>The account is not active, has no birth date or is under 18.</summary>
    public sealed record NotEligible : ListBlocksResult;

    /// <summary>The caller is not a WeCan account.</summary>
    public sealed record Forbidden : ListBlocksResult;
}
