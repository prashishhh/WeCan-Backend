using WeCan.Application.Features.Safety.Blocks;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Safety.UnblockUser;

/// <summary>Removes the caller's block on a person.</summary>
/// <remarks>
/// A block the other person made stays, and the answer does not hint at it. An account that is unknown or was never
/// blocked gives the same answer, because the wanted state is already there.
/// </remarks>
public sealed class UnblockUserHandler(ICurrentCaller caller, IBlocks blocks)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<UnblockUserResult> HandleAsync(Guid otherId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new UnblockUserResult.Forbidden();
        }

        return await blocks.UnblockAsync(account.UserId, otherId, cancellationToken) switch
        {
            BlockChange.Done => new UnblockUserResult.Unblocked(),
            BlockChange.NotEligible => new UnblockUserResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected unblock outcome.")
        };
    }
}
