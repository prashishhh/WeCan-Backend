using WeCan.Domain.Features.Users;

namespace WeCan.Application.Features.Users.AccountDeletion;

/// <summary>What follows a deletion request, from the app or from the account page.</summary>
public sealed class ScheduledDeletions(IAppleAccessRevocation apple, DeletionNotices notices, IAccountEvents events)
{
    /// <summary>
    /// Revokes WeCan's access to a linked Apple ID and sends the notice. The request is committed, so this runs even if
    /// the caller has gone, and never undoes the request.
    /// </summary>
    public async Task<AppleRevocation> FollowUpAsync(Guid userId, DeletionRequestOutcome.Scheduled scheduled,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(scheduled);
        var revocation = await apple.RevokeAsync(userId, CancellationToken.None);
        if (revocation == AppleRevocation.Revoked)
        {
            await events.RecordAsync(AccountEvents.AppleAccessRevoked, userId, now, CancellationToken.None);
        }

        await notices.SendAsync(userId, scheduled.Email, DeletionNotice.Requested, scheduled.DueAt, now);
        return revocation;
    }
}
