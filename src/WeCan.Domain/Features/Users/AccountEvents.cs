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
}
