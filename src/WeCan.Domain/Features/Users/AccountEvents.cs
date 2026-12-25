namespace WeCan.Domain.Features.Users;

/// <summary>
/// Security event types recorded for changes to an account's state. An event holds only its type, its time and the
/// account identifier. Addresses, names and provider identifiers are never recorded.
/// </summary>
public static class AccountEvents
{
    /// <summary>The holder asked to delete the account. Every device was signed out at the same time.</summary>
    public const string DeletionRequested = "account.deletion_requested";

    /// <summary>The holder signed in and chose to keep the account, within the recovery window.</summary>
    public const string DeletionCancelled = "account.deletion_cancelled";

    /// <summary>
    /// The recovery window closed and the account's personal data was removed. The event keeps the account identifier
    /// only, which no longer leads to any personal data.
    /// </summary>
    public const string Deleted = "account.deleted";

    /// <summary>Apple confirmed that WeCan's access to the account's Apple ID was revoked.</summary>
    public const string AppleAccessRevoked = "account.apple_access_revoked";

    /// <summary>A deletion notice was accepted by the email provider. Records no address.</summary>
    public const string DeletionNotified = "account.deletion_notified";

    /// <summary>The holder deactivated the account. Every device was signed out at the same time.</summary>
    public const string Deactivated = "account.deactivated";

    /// <summary>The holder signed in and chose to reactivate the account.</summary>
    public const string Reactivated = "account.reactivated";

    /// <summary>A deactivation or reactivation notice was accepted by the email provider. Records no address.</summary>
    public const string DeactivationNotified = "account.deactivation_notified";

    /// <summary>The holder changed the account's display name. Records neither name.</summary>
    public const string DisplayNameChanged = "account.display_name_changed";

    /// <summary>The holder changed the account's username; the old one is held for 30 days. Records neither name.</summary>
    public const string UsernameChanged = "account.username_changed";

    /// <summary>
    /// Apple reported that the person stopped using Sign in with Apple for WeCan. Every device was signed out; the
    /// link stays, so signing in with Apple again asks for consent again.
    /// </summary>
    public const string AppleConsentRevoked = "account.apple_consent_revoked";

    /// <summary>
    /// Apple reported that the account's Apple ID was deleted. Every device was signed out, and the link was removed
    /// when the account has another way to sign in.
    /// </summary>
    public const string AppleIdDeleted = "account.apple_id_deleted";

    /// <summary>Staff suspended the account. Every device was signed out at the same time.</summary>
    public const string Suspended = "account.suspended";

    /// <summary>A manager banned the account. Every device was signed out at the same time.</summary>
    public const string Banned = "account.banned";

    /// <summary>A suspension ended, or staff took a suspension or ban back.</summary>
    public const string RestrictionEnded = "account.restriction_ended";
}
