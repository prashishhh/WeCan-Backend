using WeCan.Application.Features.Safety.Reports;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Domain.Features.Safety;

namespace WeCan.Application.Features.Safety.ReportContent;

/// <summary>Reports a person or something they published to WeCan's staff.</summary>
/// <remarks>
/// A report is accepted although the reported person hid their profile, blocked the caller or left, so nobody can escape
/// a report that way, and the answer never reveals which of these happened.
/// </remarks>
public sealed class ReportContentHandler(ICurrentCaller caller, IReports reports, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<ReportContentResult> HandleAsync(ReportContentCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new ReportContentResult.Forbidden();
        }

        if (ReportCodes.ParseTarget(command.TargetType) is not { } target
            || (target is ReportTarget.Profile && command.TargetId == account.UserId))
        {
            return new ReportContentResult.InvalidTarget();
        }

        if (ReportCodes.ParseReason(command.Reason) is not { } reason || !ReportRules.Fits(target, reason))
        {
            return new ReportContentResult.InvalidReason();
        }

        // An empty note is no note, not a wrong one.
        var note = string.IsNullOrWhiteSpace(command.Note) ? null : ReportNote.TryCreate(command.Note);
        if (note is null && !string.IsNullOrWhiteSpace(command.Note))
        {
            return new ReportContentResult.InvalidNote();
        }

        return await reports.FileAsync(
            new NewReport(account.UserId, target, command.TargetId, reason, note, clock.GetUtcNow()),
            cancellationToken) switch
        {
            ReportFiling.Filed filed => new ReportContentResult.Reported(filed.ReportId),
            ReportFiling.NotFound => new ReportContentResult.NotFound(),
            ReportFiling.LimitReached limit => new ReportContentResult.LimitReached(limit.RetryAfter),
            ReportFiling.NotEligible => new ReportContentResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected report outcome.")
        };
    }
}
