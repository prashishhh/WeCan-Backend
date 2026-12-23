namespace WeCan.Api.Features.Login;

/// <summary>
/// Names the kind of device a sign-in came from, so a person choosing a device to sign out can tell them apart.
/// </summary>
/// <remarks>
/// Only a coarse kind is kept, never the browser string itself, which can narrow down a person. The value is a hint
/// supplied by the browser and decides nothing.
/// </remarks>
internal static class DeviceLabel
{
    /// <summary>Returns one of a few fixed labels for a browser's User-Agent.</summary>
    public static string FromUserAgent(string? userAgent) => userAgent switch
    {
        null => "Other device",
        _ when userAgent.Contains("iPad", StringComparison.Ordinal) => "iPad",
        _ when userAgent.Contains("iPhone", StringComparison.Ordinal) => "iPhone",
        _ when userAgent.Contains("Android", StringComparison.Ordinal) => "Android device",
        _ when userAgent.Contains("Macintosh", StringComparison.Ordinal) => "Mac",
        _ when userAgent.Contains("Windows", StringComparison.Ordinal) => "Windows computer",
        _ => "Other device"
    };
}
