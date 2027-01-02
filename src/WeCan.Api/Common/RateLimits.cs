using WeCan.Application.RateLimiting;

namespace WeCan.Api.Common;

/// <summary>Names and limits of the API rate-limiting policies.</summary>
internal static class RateLimits
{
    /// <summary>Shared by start and resend, so one client address cannot multiply sends across both routes.</summary>
    public const string RegistrationSend = "registration-send";
    public const int RegistrationSendPerHour = 30;

    /// <summary>Shared by all profile steps, including availability probes and suggestion requests.</summary>
    public const string RegistrationProfile = "registration-profile";
    public const int RegistrationProfilePerAddressPerHour = 600;
    public const int RegistrationProfilePerMinute = 60;

    /// <summary>
    /// Username checks per signed-in account, the same budget as at sign-up. The app asks at each pause in typing, and
    /// the limit keeps one account from testing long lists of names.
    /// </summary>
    public const string UsernameCheck = "username-check";
    public const int UsernameChecksPerAccountPerMinute = 60;

    /// <summary>
    /// Requests per signed-in account to confirm who is using its session. One confirmation takes two requests; the
    /// password itself is limited on the sign-in page.
    /// </summary>
    public const string SessionConfirmation = "session-confirmation";
    public const int SessionConfirmationsPerAccountPerMinute = 20;

    /// <summary>Code checks per client address, on top of the five guesses each code allows.</summary>
    public const string RegistrationVerify = "registration-verify";
    public const int RegistrationVerifyPerHour = 60;

    /// <summary>
    /// Requests per client address to the token server's anonymous endpoints: discovery, keys, authorize and token.
    /// Each signed-in device refreshes about four times an hour, so the budget leaves room for many devices behind
    /// one carrier address while bounding the database work one address can cause.
    /// </summary>
    public const string TokenServer = "token-server";
    public const int TokenServerPerAddressPerHour = 300;

    /// <summary>
    /// Requests per client address to the sign-in page, showing and posting the form together. Password attempts
    /// are also limited per network and per email address across all servers; this per-server limit bounds the
    /// rest, such as repeated page loads.
    /// </summary>
    public const string SignIn = "sign-in";
    public const int SignInPerAddressPerHour = 120;

    /// <summary>
    /// Requests per client address to the forgot-password routes, start, code check and new password together.
    /// Codes sent and codes checked are also limited across servers below.
    /// </summary>
    public const string PasswordReset = "password-reset";
    public const int PasswordResetPerAddressPerHour = 60;

    /// <summary>
    /// Notifications per client address to the Apple notification route. Apple sends one per change of a person's
    /// Apple ID, from a few addresses; the budget bounds the signature checks anyone else can cause.
    /// </summary>
    public const string AppleNotifications = "apple-notifications";
    public const int AppleNotificationsPerAddressPerHour = 600;

    /// <summary>
    /// Discovery requests per account, all its routes together. An area search sends a request at each pause in typing,
    /// so the budget leaves room for quick use while bounding what one account can ask of the database.
    /// </summary>
    public const string Discovery = "discovery";
    public const int DiscoveryPerAccountPerMinute = 120;

    /// <summary>
    /// Chat requests per account, all its routes and new live connections together. A quick exchange reads and marks
    /// once for each message, so the budget is wider than the limit on sending, which the database counts.
    /// </summary>
    public const string Chat = "chat";
    public const int ChatPerAccountPerMinute = 300;

    /// <summary>
    /// Fitness band requests per account, all its routes together. The app copies readings every few hours, so the
    /// budget leaves room for retries and little else.
    /// </summary>
    public const string Band = "band";
    public const int BandPerAccountPerMinute = 60;

    /// <summary>
    /// Photos opened per client address while development serves them from a folder. In production the route serves
    /// nothing, and the budget bounds what guessing at it costs.
    /// </summary>
    public const string Media = "media";
    public const int MediaPerAddressPerHour = 3_000;

    /// <summary>
    /// Requests per client address to staff sign-in and staff invitations. The attempts themselves are also limited
    /// across servers, per network address and per email address.
    /// </summary>
    public const string StaffSignIn = "staff-sign-in";
    public const int StaffSignInPerAddressPerHour = 120;

    /// <summary>Requests per member of the team, all staff routes together.</summary>
    public const string Staff = "staff";
    public const int StaffPerAccountPerMinute = 300;

    /// <summary>
    /// Requests per client address to staff routes, counted before the bearer is looked up. The whole team may work
    /// behind one office address or behind the dashboard's own server, so the budget is wide.
    /// </summary>
    public const string StaffAddress = "staff-address";
    public const int StaffPerAddressPerHour = 20_000;

    /// <summary>Forgot-password codes one client address may request per hour, across all servers.</summary>
    public const int PasswordResetSendsPerHour = 10;

    /// <summary>Forgot-password code checks per client address per hour, on top of the five guesses each code allows.</summary>
    public const int PasswordResetVerifiesPerHour = 30;

    /// <summary>The optional header carrying the app's random installation id.</summary>
    public const string InstallationHeader = "X-Installation-Id";

    /// <summary>
    /// Shared across servers: sends per client address, the same budget as <see cref="RegistrationSendPerHour"/>.
    /// </summary>
    public static readonly SharedLimit SharedSendsPerAddress =
        new("registration-send-address", RegistrationSendPerHour, TimeSpan.FromHours(1));

    /// <summary>Shared across servers: code checks per client address.</summary>
    public static readonly SharedLimit SharedVerifiesPerAddress =
        new("registration-verify-address", RegistrationVerifyPerHour, TimeSpan.FromHours(1));

    /// <summary>Shared across servers: forgot-password code requests per client address.</summary>
    public static readonly SharedLimit SharedPasswordResetSendsPerAddress =
        new("password-reset-send-address", PasswordResetSendsPerHour, TimeSpan.FromHours(1));

    /// <summary>Shared across servers: forgot-password code checks per client address.</summary>
    public static readonly SharedLimit SharedPasswordResetVerifiesPerAddress =
        new("password-reset-verify-address", PasswordResetVerifiesPerHour, TimeSpan.FromHours(1));

    /// <summary>
    /// Shared across servers: starts per app installation. An abuse signal only: the id is chosen by the client and
    /// proves nothing about the device. Requests without the header are limited by address alone.
    /// </summary>
    public static readonly SharedLimit SharedStartsPerInstallation =
        new("registration-start-installation", 10, TimeSpan.FromHours(1));
}
