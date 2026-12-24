namespace WeCan.Application.Features.Users.AppleNotifications;

/// <summary>Applies what Apple reports about an Apple ID to the account linked to it.</summary>
/// <remarks>
/// Apple may send a notification more than once, or not at all, so every change is safe to repeat: a second delivery
/// finds the devices already signed out and the link already removed.
/// </remarks>
public interface IAppleIdentityChanges
{
    /// <summary>
    /// The person stopped using Sign in with Apple for WeCan: removes Apple's stored token and signs out every device
    /// of the linked account. The link stays, so a later Apple sign-in asks for consent again.
    /// </summary>
    /// <param name="subject">Apple's identifier of the Apple ID.</param>
    /// <param name="now">When the notification arrived.</param>
    /// <param name="cancellationToken">Cancels the change before it commits.</param>
    Task<AppleIdentityChange> RevokeConsentAsync(string subject, DateTimeOffset now,
        CancellationToken cancellationToken);

    /// <summary>
    /// The person deleted their Apple ID: removes Apple's stored token and signs out every device of the linked
    /// account. An account with another way to sign in loses the Apple link. An active or deactivated account with no
    /// other way to sign in can never be reached again, so its deletion is scheduled as if its holder had asked.
    /// </summary>
    /// <param name="subject">Apple's identifier of the Apple ID.</param>
    /// <param name="now">When the notification arrived.</param>
    /// <param name="cancellationToken">Cancels the change before it commits.</param>
    Task<AppleIdentityChange> RemoveAppleIdAsync(string subject, DateTimeOffset now,
        CancellationToken cancellationToken);
}

/// <summary>What a notification changed.</summary>
public abstract record AppleIdentityChange
{
    private AppleIdentityChange()
    {
    }

    /// <summary>No account is linked to the Apple ID. Only a stored token, if any, was removed.</summary>
    public sealed record NotLinked : AppleIdentityChange;

    /// <summary>Every device of the account was signed out; the link stays.</summary>
    /// <param name="UserId">The account.</param>
    public sealed record SignedOut(Guid UserId) : AppleIdentityChange;

    /// <summary>Every device was signed out and the Apple link removed; the account keeps another way to sign in.</summary>
    /// <param name="UserId">The account.</param>
    /// <param name="Email">The account's confirmed address for the notice, or null.</param>
    public sealed record Unlinked(Guid UserId, string? Email) : AppleIdentityChange;

    /// <summary>Every device was signed out and the account's deletion scheduled, as after the holder's request.</summary>
    /// <param name="UserId">The account.</param>
    /// <param name="Email">The account's confirmed address for the notice, or null.</param>
    /// <param name="DeletesAt">When the deletion completes unless the account is kept.</param>
    public sealed record DeletionScheduled(Guid UserId, string? Email, DateTimeOffset DeletesAt) : AppleIdentityChange;
}
