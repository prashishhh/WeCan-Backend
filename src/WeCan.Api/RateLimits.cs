using WeCan.Application.RateLimiting;

namespace WeCan.Api;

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

    /// <summary>
    /// Shared across servers: starts per app installation. An abuse signal only: the id is chosen by the client and
    /// proves nothing about the device. Requests without the header are limited by address alone.
    /// </summary>
    public static readonly SharedLimit SharedStartsPerInstallation =
        new("registration-start-installation", 10, TimeSpan.FromHours(1));
}
