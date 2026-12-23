using WeCan.Application.Features.Users.AccountDeletion;
using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Users.AccountDeactivation;

/// <summary>
/// Sends a deactivation notice once the change has committed, and records that the email provider accepted it.
/// </summary>
/// <remarks>
/// A notice is sent even if the caller has gone, because the change it describes already happened. A failed send is
/// only not recorded; it never undoes the change.
/// </remarks>
public sealed class DeactivationNotices(IAccountDeactivationEmailSender emails, IAccountEvents events)
{
    /// <summary>Sends the notice to <paramref name="email"/>, when the account has a confirmed address.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="email">The account's confirmed address, or null.</param>
    /// <param name="notice">What happened.</param>
    /// <param name="now">When it happened.</param>
    public async Task SendAsync(Guid userId, string? email, DeactivationNotice notice, DateTimeOffset now)
    {
        if (email is not null
            && await emails.SendDeactivationNoticeAsync(email, notice, now, CancellationToken.None))
        {
            await events.RecordAsync(AccountEvents.DeactivationNotified, userId, now, CancellationToken.None);
        }
    }
}
