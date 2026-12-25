using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Moderation.Decisions;

/// <summary>Who decides, why and when. Every decision is recorded with them.</summary>
/// <param name="StaffId">The member of the team.</param>
/// <param name="Reason">Why, for the team only. Null when the decision itself says why, as the check of a photo does.</param>
/// <param name="At">When.</param>
public sealed record StaffDecision(Guid StaffId, ActionReason? Reason, DateTimeOffset At)
{
    /// <summary>Returns null when the reason is missing or not usable.</summary>
    internal static StaffDecision? TryCreate(StaffAccess by, string? reason, DateTimeOffset now) =>
        ActionReason.TryCreate(reason) is { } why ? new StaffDecision(by.StaffId, why, now) : null;

    /// <summary>A decision that needs no further words.</summary>
    internal static StaffDecision WithoutReason(StaffAccess by, DateTimeOffset now) =>
        new(by.StaffId, Reason: null, now);
}
