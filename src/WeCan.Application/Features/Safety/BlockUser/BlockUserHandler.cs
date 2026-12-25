using WeCan.Application.Features.Safety.Blocks;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Safety.BlockUser;

/// <summary>Blocks a person for the caller, at once and in both directions. No reason is asked.</summary>
public sealed class BlockUserHandler(ICurrentCaller caller, IBlocks blocks, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<BlockUserResult> HandleAsync(Guid otherId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new BlockUserResult.Forbidden();
        }

        if (otherId == account.UserId)
        {
            return new BlockUserResult.Oneself();
        }

        return await blocks.BlockAsync(account.UserId, otherId, clock.GetUtcNow(), cancellationToken) switch
        {
            BlockChange.Done => new BlockUserResult.Blocked(),
            BlockChange.NotFound => new BlockUserResult.NotFound(),
            BlockChange.NotEligible => new BlockUserResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected block outcome.")
        };
    }
}
