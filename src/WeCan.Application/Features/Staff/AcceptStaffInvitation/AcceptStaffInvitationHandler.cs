using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.CompleteRegistration;
using WeCan.Application.Features.Staff.Invitations;
using WeCan.Application.Features.Staff.OpenStaffInvitation;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Login;
using WeCan.Domain.Features.Staff;

namespace WeCan.Application.Features.Staff.AcceptStaffInvitation;

/// <summary>
/// Sets the invited person's password and authenticator app. It never signs them in: the first sign-in proves that both
/// work.
/// </summary>
public sealed class AcceptStaffInvitationHandler(IStaffInvitations invitations, IVerificationHasher hasher,
    ISharedRateLimits limits, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    /// <param name="token">The secret from the invitation link.</param>
    /// <param name="password">The new password. The rules are those of the app.</param>
    /// <param name="code">The current code of the authenticator app.</param>
    /// <param name="clientAddress">The network address, for the attempt limit shared with opening.</param>
    /// <param name="cancellationToken">Cancels the operation before it is saved.</param>
    public async Task<AcceptStaffInvitationResult> HandleAsync(string? token, string? password, string? code,
        string clientAddress, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (await limits.TryAcquireAsync(OpenStaffInvitationHandler.PerAddress, clientAddress, cancellationToken)
            is { } wait)
        {
            return new AcceptStaffInvitationResult.Limited(wait);
        }

        if (!StaffRules.IsWellFormedToken(token))
        {
            return new AcceptStaffInvitationResult.Invalid();
        }

        if (string.IsNullOrEmpty(password))
        {
            return new AcceptStaffInvitationResult.PasswordRefused(PasswordProblem.TooShort);
        }

        if (password.Length > LoginLimits.MaxPasswordLength)
        {
            return new AcceptStaffInvitationResult.PasswordRefused(PasswordProblem.TooLong);
        }

        return await invitations.AcceptAsync(hasher.StaffInvitationVerifier(token!), password, code ?? "",
            clock.GetUtcNow(), cancellationToken) switch
        {
            StaffSetUpOutcome.Done => new AcceptStaffInvitationResult.Accepted(),
            StaffSetUpOutcome.InvalidInvitation => new AcceptStaffInvitationResult.Invalid(),
            StaffSetUpOutcome.WrongCode => new AcceptStaffInvitationResult.WrongCode(),
            StaffSetUpOutcome.PasswordRefused refused => new AcceptStaffInvitationResult.PasswordRefused(refused.Problem),
            _ => throw new InvalidOperationException("Unexpected invitation outcome.")
        };
    }
}
