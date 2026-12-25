using WeCan.Application.Features.Moderation.ContentChecks;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.GetContentCheck;

/// <summary>Opens a community, event or listing from the waiting list.</summary>
public sealed class GetContentCheckHandler(ICurrentStaff caller, IContentChecks checks)
{
    /// <summary>Runs the operation.</summary>
    public async Task<GetContentCheckResult> HandleAsync(Guid checkId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new GetContentCheckResult.Forbidden();
        }

        return await checks.FindAsync(access.StaffId, checkId, cancellationToken) is { } item
            ? new GetContentCheckResult.Found(item)
            : new GetContentCheckResult.NotFound();
    }
}
