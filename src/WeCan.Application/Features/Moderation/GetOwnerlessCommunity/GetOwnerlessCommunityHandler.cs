using WeCan.Application.Features.Moderation.OwnerlessCommunities;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.GetOwnerlessCommunity;

/// <summary>Opens a read-only community that needs an owner.</summary>
public sealed class GetOwnerlessCommunityHandler(ICurrentStaff caller, IOwnerlessCommunities communities)
{
    /// <summary>Runs the operation.</summary>
    public async Task<GetOwnerlessCommunityResult> HandleAsync(Guid communityId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new GetOwnerlessCommunityResult.Forbidden();
        }

        return await communities.FindAsync(access.StaffId, communityId, cancellationToken) is { } item
            ? new GetOwnerlessCommunityResult.Found(item)
            : new GetOwnerlessCommunityResult.NotFound();
    }
}
