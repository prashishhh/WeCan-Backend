using System.Security.Cryptography;
using System.Text;
using OpenIddict.Abstractions;

namespace WeCan.Api.Features.Login;

/// <summary>
/// The short-lived cookie that carries an offer to link a Google or Apple identity from the sign-in page that made it
/// to the password sign-in that accepts it, and the digest that binds the offer to its authorization request.
/// </summary>
/// <remarks>
/// <para>
/// The cookie is HTTP-only and lives five minutes, like its offer. It is same-site lax, like the provider ticket
/// cookie: the page that sets it is reached by a redirect that began on the provider's site. Over HTTPS it uses the
/// <c>__Host-</c> prefix, which also forces Secure, the root path and no domain.
/// </para>
/// <para>
/// A wrong password keeps the cookie, so the person can try again while the offer lives. Any other answer to the
/// password removes it.
/// </para>
/// </remarks>
internal static class LinkOfferCookie
{
    private const string SecureName = "__Host-wecan-link";
    private const string DevelopmentName = "wecan-link";

    /// <summary>The cookie name for this request's scheme.</summary>
    public static string Name(HttpRequest request) => request.IsHttps ? SecureName : DevelopmentName;

    /// <summary>Stores the offer in the browser until it expires.</summary>
    public static void Set(HttpResponse response, string offer, DateTimeOffset expiresAt) =>
        response.Cookies.Append(Name(response.HttpContext.Request), offer,
            Options(response.HttpContext.Request, expiresAt));

    /// <summary>Reads the offer without removing it.</summary>
    public static string? Read(HttpRequest request) =>
        request.Cookies.TryGetValue(Name(request), out var offer) ? offer : null;

    /// <summary>Removes the cookie from the browser.</summary>
    public static void Delete(HttpContext context) =>
        context.Response.Cookies.Delete(Name(context.Request), Options(context.Request, expiresAt: null));

    /// <summary>
    /// The digest of an authorization request's client, return address, state and PKCE challenge. Unlike the
    /// provider ticket's binding it does not depend on the address, because the password that accepts the offer is
    /// posted with the request's parameters in the form instead of the query string. Each value is length-prefixed,
    /// so no two requests share a digest by shifting text between values.
    /// </summary>
    public static byte[] Binding(OpenIddictRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var canonical = new StringBuilder();
        foreach (var value in new[] { request.ClientId, request.RedirectUri, request.State, request.CodeChallenge })
        {
            var text = value ?? string.Empty;
            canonical.Append(text.Length).Append(':').Append(text).Append('\n');
        }

        return SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()));
    }

    private static CookieOptions Options(HttpRequest request, DateTimeOffset? expiresAt) => new()
    {
        HttpOnly = true,
        Secure = request.IsHttps,
        SameSite = SameSiteMode.Lax,
        Path = "/",
        Expires = expiresAt,
        IsEssential = true
    };
}
