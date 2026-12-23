using System.Security.Cryptography;
using System.Text;

namespace WeCan.Api.Features.Login;

/// <summary>
/// The short-lived cookie that carries a provider sign-in ticket from the provider's callback back to the
/// authorization request that started it, and the digest that binds the ticket to that request.
/// </summary>
/// <remarks>
/// The cookie is HTTP-only and lives five minutes, like its ticket. It is same-site lax rather than strict: the
/// browser arrives from the provider's site, and a strict cookie is not sent on a navigation that began on another
/// site. Over HTTPS it uses the <c>__Host-</c> prefix, which also forces Secure, the root path and no domain. Plain
/// HTTP is possible only in development, where the token server allows a loopback issuer.
/// </remarks>
internal static class ExternalSignInCookie
{
    private const string SecureName = "__Host-wecan-external";
    private const string DevelopmentName = "wecan-external";

    /// <summary>The cookie name for this request's scheme.</summary>
    public static string Name(HttpRequest request) => request.IsHttps ? SecureName : DevelopmentName;

    /// <summary>Stores the ticket in the browser until it expires.</summary>
    public static void Set(HttpResponse response, string ticket, DateTimeOffset expiresAt)
    {
        response.Cookies.Append(Name(response.HttpContext.Request), ticket, Options(response.HttpContext.Request,
            expiresAt));
    }

    /// <summary>Reads the ticket and removes the cookie, so the browser sends it once at most.</summary>
    public static string? Take(HttpContext context)
    {
        var name = Name(context.Request);
        if (!context.Request.Cookies.TryGetValue(name, out var ticket))
        {
            return null;
        }

        context.Response.Cookies.Delete(name, Options(context.Request, expiresAt: null));
        return ticket;
    }

    /// <summary>
    /// The digest of an authorization request address: path base, path and query string exactly as sent. The
    /// callback computes it from the address it returns to, and the authorization request from its own address.
    /// </summary>
    public static byte[] Binding(string pathAndQuery) => SHA256.HashData(Encoding.UTF8.GetBytes(pathAndQuery));

    /// <summary>The address of the current request, in the form <see cref="Binding"/> expects.</summary>
    public static string PathAndQuery(HttpRequest request) =>
        $"{request.PathBase}{request.Path}{request.QueryString}";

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
