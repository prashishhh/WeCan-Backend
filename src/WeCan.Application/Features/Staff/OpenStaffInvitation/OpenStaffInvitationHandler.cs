using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Staff.Invitations;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.OpenStaffInvitation;

/// <summary>Shows an invited person who they are and the secret for their authenticator app.</summary>
public sealed class OpenStaffInvitationHandler(IStaffInvitations invitations, IVerificationHasher hasher,
    ISharedRateLimits limits, TimeProvider clock)
{
    /// <summary>Openings and uses of invitations per network address, shared by every server.</summary>
    public static readonly SharedLimit PerAddress =
        new("staff-invitation-address", StaffRules.AttemptsPerAddress, StaffRules.AttemptWindow);

    /// <summary>Runs the operation.</summary>
    /// <param name="token">The secret from the invitation link.</param>
    /// <param name="clientAddress">The network address, for the attempt limit.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    public async Task<OpenStaffInvitationResult> HandleAsync(string? token, string clientAddress,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (await limits.TryAcquireAsync(PerAddress, clientAddress, cancellationToken) is { } wait)
        {
            return new OpenStaffInvitationResult.Limited(wait);
        }

        if (!StaffRules.IsWellFormedToken(token) || await invitations.OpenAsync(hasher.StaffInvitationVerifier(token!),
            clock.GetUtcNow(), cancellationToken) is not { } open)
        {
            return new OpenStaffInvitationResult.Invalid();
        }

        return new OpenStaffInvitationResult.Opened(open.Name, open.Email, StaffRules.Code(open.Role),
            AuthenticatorCode.SetupAddress(open.AuthenticatorSecret, open.Email),
            AuthenticatorCode.ToText(open.AuthenticatorSecret), open.ExpiresAt);
    }
}
