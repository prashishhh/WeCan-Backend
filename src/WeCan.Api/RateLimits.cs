namespace WeCan.Api;

/// <summary>Names and limits of the API rate-limiting policies.</summary>
internal static class RateLimits
{
    public const string RegistrationStart = "registration-start";
    public const int RegistrationStartPerHour = 30;
}
