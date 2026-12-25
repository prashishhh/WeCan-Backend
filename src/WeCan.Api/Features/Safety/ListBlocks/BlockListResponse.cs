using WeCan.Application.Features.Safety.Blocks;
using WeCan.Application.Paging;

namespace WeCan.Api.Features.Safety.ListBlocks;

/// <summary>One page of the people the caller blocked.</summary>
/// <param name="Items">The newest block first.</param>
/// <param name="NextCursor">Sent back as <c>cursor</c> for the next page, or null when nothing follows.</param>
public sealed record BlockListResponse(IReadOnlyList<BlockedPersonResponse> Items, string? NextCursor)
{
    /// <summary>Maps the application's page to the contract.</summary>
    internal static BlockListResponse From(Page<BlockedPerson> page) => new(
        [.. page.Items.Select(person => new BlockedPersonResponse(person.UserId, person.DisplayName, person.Username,
            person.BlockedAt))],
        page.Next?.Encode());
}

/// <summary>A person the caller blocked.</summary>
/// <param name="UserId">The identifier that unblocks them.</param>
/// <param name="DisplayName">Their display name.</param>
/// <param name="Username">Their username.</param>
/// <param name="BlockedAt">When the caller blocked them, in UTC.</param>
public sealed record BlockedPersonResponse(Guid UserId, string DisplayName, string Username, DateTimeOffset BlockedAt);
