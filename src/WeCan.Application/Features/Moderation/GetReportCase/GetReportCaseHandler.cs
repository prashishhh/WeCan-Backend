using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Moderation.Photos;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.GetReportCase;

/// <summary>
/// Opens one report case. A case about the caller, their connection or the team looks like a missing one, so nobody
/// learns from it that they were reported.
/// </summary>
public sealed class GetReportCaseHandler(ICurrentStaff caller, IReportCases cases, IPhotoStorage storage)
{
    /// <summary>Runs the operation.</summary>
    public async Task<GetReportCaseResult> HandleAsync(Guid caseId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new GetReportCaseResult.Forbidden();
        }

        return await cases.FindAsync(access.StaffId, caseId, cancellationToken) is { } found
            ? new GetReportCaseResult.Found(found, ReviewedPhoto.From(found.Photos, storage))
            : new GetReportCaseResult.NotFound();
    }
}
