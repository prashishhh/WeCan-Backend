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

    /// <summary>A new-device email was accepted by the email provider. Records no address or device.</summary>
    public const string NewDeviceNotified = "session.new_device_notified";
}
