using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.Photos;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Media;

namespace WeCan.Application.Features.Moderation.RefusePhoto;

/// <summary>Refuses a photo and tells its person why, so that they can add a better one.</summary>
public sealed class RefusePhotoHandler(ICurrentStaff caller, IPhotoChecks checks, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="photoId">The photo.</param>
    /// <param name="refusal">The code of why, which the person is told.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    public async Task<DecisionResult> HandleAsync(Guid photoId, string? refusal, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new DecisionResult.Forbidden();
        }

        return PhotoRules.Refusal(refusal) is { } why
            ? DecisionResult.From(await checks.RefuseAsync(photoId, why,
                StaffDecision.WithoutReason(access, clock.GetUtcNow()), cancellationToken))
            : new DecisionResult.Invalid("refusal");
    }
}
