using WeCan.Application.Paging;

namespace WeCan.Application.Features.Safety.Blocks;

/// <summary>
/// The people one account blocked. A block works in both directions, whoever made it, and the other person is never
/// told. Each change rechecks, under a lock, that the account may use Discovery.
/// </summary>
public interface IBlocks
{
    /// <summary>
    /// Blocks a person. Repeating it changes nothing. A request or an acceptance between the two people takes the same
    /// lock, so neither can slip past a block.
    /// </summary>
    Task<BlockChange> BlockAsync(Guid userId, Guid otherId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Removes the caller's own block. It restores nothing the block ended.</summary>
    Task<BlockChange> UnblockAsync(Guid userId, Guid otherId, CancellationToken cancellationToken);

    /// <summary>The people the account blocked, the newest first, or null when it may not use Discovery.</summary>
    Task<Page<BlockedPerson>?> ListAsync(Guid userId, PageRequest page, CancellationToken cancellationToken);
}

/// <summary>A person on the caller's own block list.</summary>
/// <param name="UserId">The blocked account.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="Username">The username.</param>
/// <param name="BlockedAt">When the caller blocked them.</param>
public sealed record BlockedPerson(Guid UserId, string DisplayName, string Username, DateTimeOffset BlockedAt);

/// <summary>The outcome of changing a block in the database.</summary>
public enum BlockChange
{
    /// <summary>The block now is as wanted, or already was.</summary>
    Done,

    /// <summary>No such account exists. Nothing changed.</summary>
    NotFound,

    /// <summary>The caller may not use Discovery. Nothing changed.</summary>
    NotEligible
}
