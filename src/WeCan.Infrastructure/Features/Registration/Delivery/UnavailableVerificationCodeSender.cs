using WeCan.Application.Features.Login.PasswordReset;
using WeCan.Application.Features.Login.Sessions;
using WeCan.Application.Features.Login.SignInMethods;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Moderation.StaffAlerts;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.Features.Staff.Invitations;
using WeCan.Application.Features.Users.AccountDeactivation;
using WeCan.Application.Features.Users.AccountDeletion;

namespace WeCan.Infrastructure.Features.Registration.Delivery;

/// <summary>Default until an email provider adapter is configured. Sends nothing.</summary>
internal sealed class UnavailableVerificationCodeSender
    : IVerificationCodeSender, IWelcomeEmailSender, INewDeviceEmailSender, IPasswordResetEmailSender,
        ISignInMethodEmailSender, IAccountDeletionEmailSender, IAccountDeactivationEmailSender,
        IStaffInvitationEmailSender, IModerationEmailSender, IStaffAlertEmailSender
{
    public Task<bool> SendModerationNoticeAsync(string email, ModerationNotice notice,
        CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> SendStaffAlertAsync(string email, StaffAlert alert, CancellationToken cancellationToken) =>
        Task.FromResult(false);

    public Task<bool> SendStaffInvitationAsync(string email, Uri link, TimeSpan expiresIn,
        CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> SendDeletionNoticeAsync(string email, DeletionNotice notice, DateTimeOffset deletesAt,
        CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> SendDeactivationNoticeAsync(string email, DeactivationNotice notice, DateTimeOffset changedAt,
        CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> SendSignInMethodChangedAsync(string email, string providerName, bool linked,
        DateTimeOffset changedAt, CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> SendPasswordResetCodeAsync(string email, string code, TimeSpan expiresIn,
        CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> SendPasswordChangedAsync(string email, DateTimeOffset changedAt,
        CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> SendPasswordAddedAsync(string email, DateTimeOffset addedAt,
        CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> SendRegistrationCodeAsync(string email, string code, TimeSpan expiresIn,
        CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<bool> SendWelcomeAsync(string email, string username, CancellationToken cancellationToken) =>
        Task.FromResult(false);

    public Task<bool> SendNewDeviceAsync(string email, string deviceLabel, DateTimeOffset signedInAt,
        CancellationToken cancellationToken) => Task.FromResult(false);
}
