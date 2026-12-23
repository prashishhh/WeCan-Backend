using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Users.AccountDeletion;

/// <summary>
/// Sends a deletion notice after the change has committed, so it goes out even if the caller has gone, and records
/// that it was accepted. A failed send is only not recorded.
/// </summary>
public sealed class DeletionNotices(IAccountDeletionEmailSender emails, IAccountEvents events)
{
    /// <summary>Sends the notice to <paramref name="email"/>, when the account had an address.</summary>
    public async Task SendAsync(Guid userId, string? email, DeletionNotice notice, DateTimeOffset deletesAt,
        DateTimeOffset now)
    {
        if (email is not null
            && await emails.SendDeletionNoticeAsync(email, notice, deletesAt, CancellationToken.None))
        {
            await events.RecordAsync(AccountEvents.DeletionNotified, userId, now, CancellationToken.None);
        }
    }
}
