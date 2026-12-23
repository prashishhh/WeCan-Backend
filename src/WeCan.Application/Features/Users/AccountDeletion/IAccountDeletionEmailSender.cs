namespace WeCan.Application.Features.Users.AccountDeletion;

/// <summary>The three notices of an account deletion: requested, cancelled and completed.</summary>
public interface IAccountDeletionEmailSender
{
    /// <summary>
    /// Sends one notice. Returns true once the provider accepts it. A failure never undoes the change and is never
    /// retried automatically. The message holds only the kind of change and the date.
    /// </summary>
    /// <param name="email">The account's confirmed email address.</param>
    /// <param name="notice">Which notice to send.</param>
    /// <param name="deletesAt">When a requested deletion completes; ignored for the other notices.</param>
    /// <param name="cancellationToken">Cancels the send.</param>
    Task<bool> SendDeletionNoticeAsync(string email, DeletionNotice notice, DateTimeOffset deletesAt,
        CancellationToken cancellationToken);
}

/// <summary>The kinds of deletion notice.</summary>
public enum DeletionNotice
{
    /// <summary>The deletion was requested and can be cancelled until the date given.</summary>
    Requested = 1,

    /// <summary>The holder signed in and kept the account.</summary>
    Cancelled = 2,

    /// <summary>The account and its personal data were deleted.</summary>
    Completed = 3,

    /// <summary>
    /// The deletion was scheduled because the Apple ID that was the account's only way to sign in was deleted. The
    /// notice explains how to keep the account by resetting the password.
    /// </summary>
    AppleIdDeleted = 4
}
