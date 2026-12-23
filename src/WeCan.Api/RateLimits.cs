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
}
