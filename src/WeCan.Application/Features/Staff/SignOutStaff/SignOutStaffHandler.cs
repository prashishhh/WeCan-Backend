using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Staff.SignOutStaff;

/// <summary>Ends the session that asks.</summary>
public sealed class SignOutStaffHandler(ICurrentStaff caller, IStaffSessions sessions, TimeProvider clock)
{
    /// <summary>Returns false when no member of the team is signed in.</summary>
    public async Task<bool> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return false;
        }

        await sessions.EndAsync(access.SessionId, clock.GetUtcNow(), cancellationToken);
        return true;
    }
}
