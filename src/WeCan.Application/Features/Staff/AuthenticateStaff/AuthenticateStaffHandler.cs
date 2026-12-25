using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.AuthenticateStaff;

/// <summary>Finds the member of the team behind a staff bearer, on every request.</summary>
public sealed class AuthenticateStaffHandler(IStaffSessions sessions, IVerificationHasher hasher, TimeProvider clock)
{
    /// <summary>Refuses a malformed bearer before any database work.</summary>
    public Task<StaffAccess?> HandleAsync(string? token, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return StaffRules.IsWellFormedToken(token)
            ? sessions.FindAsync(hasher.StaffSessionVerifier(token!), clock.GetUtcNow(), cancellationToken)
            : Task.FromResult<StaffAccess?>(null);
    }
}
