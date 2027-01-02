namespace WeCan.Domain.Features.Login;

/// <summary>
/// Security event types recorded by sign-in. An event holds only its type, its time and, when an account was
/// identified, the account identifier. Addresses, passwords and network addresses are never recorded.
/// </summary>
public static class LoginEvents
{
    /// <summary>The password was correct and the account active. A sign-in code was issued.</summary>
    public const string Succeeded = "login.succeeded";

    /// <summary>The email address or password was wrong. Holds the account identifier when the address exists.</summary>
    public const string Failed = "login.failed";

    /// <summary>The password was correct, but the account may not sign in, for example while suspended.</summary>
    public const string Refused = "login.refused";

    /// <summary>The attempt was refused by a sign-in limit before the password was checked.</summary>
    public const string Limited = "login.limited";

    /// <summary>The password was right, but five devices were already signed in. A choice was offered.</summary>
    public const string DeviceLimitReached = "login.device_limit";

    /// <summary>A device was signed in and its session started.</summary>
    public const string SessionStarted = "session.started";

    /// <summary>A session was signed out to make room for a new device.</summary>
    public const string SessionReplaced = "session.replaced";

    /// <summary>The account holder signed a device out from the app.</summary>
    public const string SessionSignedOut = "session.signed_out";

    /// <summary>
    /// The person using a signed-in device proved who they are again, for a sensitive change. No session started.
    /// </summary>
    public const string SessionConfirmed = "session.confirmed";

    /// <summary>A new-device email was accepted by the email provider. Records no address or device.</summary>
    public const string NewDeviceNotified = "session.new_device_notified";

    /// <summary>
    /// A password reset was requested for an email address or phone number. Holds the account identifier only when
    /// an active account has that contact; a code was then sent to it.
    /// </summary>
    public const string PasswordResetRequested = "password.reset_requested";

    /// <summary>A wrong reset code was entered for a live reset request.</summary>
    public const string PasswordResetCodeRejected = "password.reset_code_rejected";

    /// <summary>A reset code was accepted and a single-use reset token issued.</summary>
    public const string PasswordResetVerified = "password.reset_verified";

    /// <summary>A reset token set a new password. Every device of the account was signed out at the same time.</summary>
    public const string PasswordResetCompleted = "password.reset";

    /// <summary>
    /// A password-changed notice was accepted by the email provider. Records no address.
    /// </summary>
    public const string PasswordChangedNotified = "password.changed_notified";

    /// <summary>
    /// A first password was added to an account made with Google or Apple. Nobody was signed out. Records no address.
    /// </summary>
    public const string PasswordAdded = "password.added";

    /// <summary>A password-added notice was accepted by the email provider. Records no address.</summary>
    public const string PasswordAddedNotified = "password.added_notified";

    /// <summary>
    /// Google or Apple confirmed a person, and the sign-in returned to its authorization request. Holds the account
    /// identifier when the provider identity is linked to one. Records no provider identifier or address.
    /// </summary>
    public const string ExternalAuthenticated = "login.external_authenticated";

    /// <summary>
    /// A provider identity without a linked account brought a verified address that an account already has. Nothing
    /// was linked: the person signs in to that account first. Records no address.
    /// </summary>
    public const string ExternalAddressInUse = "login.external_address_in_use";

    /// <summary>
    /// A Google or Apple identity was linked to the account after its password was entered. Records no provider
    /// identifier or address.
    /// </summary>
    public const string ProviderLinked = "login.provider_linked";

    /// <summary>The account holder removed a Google or Apple link from the app. Records no provider identifier.</summary>
    public const string ProviderUnlinked = "login.provider_unlinked";

    /// <summary>A link or unlink notice was accepted by the email provider. Records no address.</summary>
    public const string SignInMethodNotified = "login.sign_in_method_notified";
}
