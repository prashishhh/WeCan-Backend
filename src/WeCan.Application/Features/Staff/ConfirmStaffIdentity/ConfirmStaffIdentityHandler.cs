using System.Globalization;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.ConfirmStaffIdentity;

/// <summary>
/// Confirms with a new authenticator code that the person at the browser is still the one who signed in, before a
/// sensitive action.
/// </summary>
/// <remarks>The attempts are counted per session, so somebody at an open browser cannot guess codes.</remarks>
public sealed class ConfirmStaffIdentityHandler(ICurrentStaff caller, IStaffSessions sessions, ISharedRateLimits limits,
    TimeProvider clock)
{
    /// <summary>Codes tried per session, shared by every server.</summary>
    public static readonly SharedLimit PerSession =
        new("staff-confirm-session", StaffRules.ConfirmationsPerSession, StaffRules.AttemptWindow);

    /// <summary>Runs the operation.</summary>
    public async Task<ConfirmStaffIdentityResult> HandleAsync(string? code, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new ConfirmStaffIdentityResult.Forbidden();
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            return new ConfirmStaffIdentityResult.WrongCode();
        }

        var session = access.SessionId.ToString("D", CultureInfo.InvariantCulture);
        if (await limits.TryAcquireAsync(PerSession, session, cancellationToken) is { } wait)
        {
            return new ConfirmStaffIdentityResult.Limited(wait);
        }

        var now = clock.GetUtcNow();
        if (!await sessions.ConfirmAsync(access.SessionId, code, now, cancellationToken))
        {
            return new ConfirmStaffIdentityResult.WrongCode();
        }

        // Only wrong codes count towards the limit, so a manager with many decisions is never locked out.
        await limits.ResetAsync(PerSession, session, cancellationToken);
        return new ConfirmStaffIdentityResult.Confirmed(now + StaffRules.ConfirmedFor);
    }
}
