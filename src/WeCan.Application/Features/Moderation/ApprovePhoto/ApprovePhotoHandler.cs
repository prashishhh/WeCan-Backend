using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.Photos;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.ApprovePhoto;

/// <summary>Lets others see a photo, and tells its person.</summary>
public sealed class ApprovePhotoHandler(ICurrentStaff caller, IPhotoChecks checks, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="photoId">The photo.</param>
    /// <param name="showsFace">Whether it shows the person's own face. It has to be answered, so nobody forgets it.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    public async Task<DecisionResult> HandleAsync(Guid photoId, bool? showsFace, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        return showsFace is { } face
            ? DecisionResult.From(await checks.ApproveAsync(photoId, face,
                StaffDecision.WithoutReason(access, clock.GetUtcNow()), cancellationToken))
            : new DecisionResult.Invalid("showsFace");
    }
}
