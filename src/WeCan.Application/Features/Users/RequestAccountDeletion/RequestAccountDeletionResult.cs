using WeCan.Application.Features.Users.AccountDeletion;

namespace WeCan.Application.Features.Users.RequestAccountDeletion;

/// <summary>The outcome of a deletion request. Contains no HTTP types.</summary>
public abstract record RequestAccountDeletionResult
{
    private RequestAccountDeletionResult() { }

    /// <summary>The deletion is scheduled and every device, the calling one included, is signed out.</summary>
    /// <param name="DeletesAt">When the deletion completes, unless the holder signs in and cancels before.</param>
    /// <param name="Apple">What happened to WeCan's access to a linked Apple ID.</param>
    public sealed record Scheduled(DateTimeOffset DeletesAt, AppleRevocation Apple) : RequestAccountDeletionResult;

    /// <summary>The calling device signed in too long ago and must sign in again first. Nothing changed.</summary>
    public sealed record RecentSignInRequired : RequestAccountDeletionResult;

    /// <summary>
    /// The caller is not a WeCan account, the account is not active or the session has ended. Nothing changed.
    /// </summary>
    public sealed record Forbidden : RequestAccountDeletionResult;
}
