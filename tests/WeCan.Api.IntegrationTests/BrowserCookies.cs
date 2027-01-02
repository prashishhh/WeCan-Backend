using System.Net;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Keeps cookies as a browser does, in the time of the host under test. <see cref="CookieContainer"/> compares an
/// expiry with the real clock, so each one is moved by the difference between the two clocks before it is stored.
/// Without this, a cookie of a host whose clock is behind would be dropped at once.
/// </summary>
internal sealed class BrowserCookies(TimeProvider clock) : DelegatingHandler
{
    private const string Expires = "expires=";

    private readonly CookieContainer cookies = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var address = request.RequestUri!;
        if (cookies.GetCookieHeader(address) is { Length: > 0 } header)
        {
            request.Headers.Add("Cookie", header);
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (response.Headers.TryGetValues("Set-Cookie", out var received))
        {
            foreach (var cookie in received)
            {
                cookies.SetCookies(address, InRealTime(cookie));
            }
        }

        return response;
    }

    private string InRealTime(string cookie) => string.Join("; ", cookie.Split("; ").Select(part =>
        part.StartsWith(Expires, StringComparison.OrdinalIgnoreCase)
        && DateTimeOffset.TryParse(part[Expires.Length..], System.Globalization.CultureInfo.InvariantCulture,
            out var expiresAt) && expiresAt > DateTimeOffset.UnixEpoch
            ? Expires + (expiresAt + (DateTimeOffset.UtcNow - clock.GetUtcNow())).ToString("R")
            : part));
}
