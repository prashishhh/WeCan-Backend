using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;

namespace WeCan.Api.Features.Login;

/// <summary>
/// Renders the sign-in page as a small, self-contained HTML document. Every value written into the page is
/// HTML-encoded, and the page loads nothing else: no scripts, images, fonts or external styles.
/// </summary>
internal static class SignInPageView
{
    private const string Style = """
        *{box-sizing:border-box}
        body{margin:0;font-family:system-ui,-apple-system,"Segoe UI",Roboto,sans-serif;background:#f5f6f8;color:#1b1d21}
        main{max-width:24rem;margin:3rem auto;padding:2rem;background:#fff;border-radius:12px;box-shadow:0 1px 4px rgba(0,0,0,.08)}
        h1{font-size:1.5rem;margin:0 0 1.5rem}
        label{display:block;font-weight:600;margin:1rem 0 .35rem}
        input{width:100%;padding:.7rem;font-size:1rem;border:1px solid #c5c9d0;border-radius:8px}
        button{width:100%;margin-top:1.5rem;padding:.8rem;font-size:1rem;font-weight:600;border:0;border-radius:8px;background:#1f5fd6;color:#fff}
        p.message{margin:0 0 1rem;padding:.75rem;border-radius:8px;background:#fdecec;color:#8a1c1c}
        """;

    /// <summary>
    /// The Content-Security-Policy for the page. Only the page's own style block may apply, identified by its hash,
    /// and the page cannot be framed, change its base address or load anything.
    /// </summary>
    public static readonly string ContentSecurityPolicy =
        $"default-src 'none'; style-src 'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Style)))}'; "
        + "base-uri 'none'; frame-ancestors 'none'";

    /// <summary>Renders the page.</summary>
    /// <param name="action">Where the form posts: the authorization endpoint, without a query string.</param>
    /// <param name="parameters">
    /// The authorization request's parameters, repeated as hidden fields so the token server validates the posted
    /// request again.
    /// </param>
    /// <param name="antiforgeryField">The anti-forgery form field name.</param>
    /// <param name="antiforgeryToken">The anti-forgery request token.</param>
    /// <param name="email">The address to fill in, or null.</param>
    /// <param name="message">A message for the person, or null.</param>
    public static string Render(string action, IEnumerable<KeyValuePair<string, string>> parameters,
        string antiforgeryField, string antiforgeryToken, string? email, string? message)
    {
        var html = HtmlEncoder.Default;
        var page = new StringBuilder(2048);
        page.Append("""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="referrer" content="no-referrer">
            <title>Sign in to WeCan</title>
            <style>
            """).Append(Style).Append("""
            </style>
            </head>
            <body>
            <main>
            <h1>Sign in to WeCan</h1>

            """);
        if (message is not null)
        {
            page.Append("<p class=\"message\" role=\"alert\">").Append(html.Encode(message)).Append("</p>\n");
        }

        page.Append("<form method=\"post\" action=\"").Append(html.Encode(action)).Append("\" novalidate>\n");
        foreach (var (name, value) in parameters)
        {
            Hidden(page, html, name, value);
        }

        Hidden(page, html, antiforgeryField, antiforgeryToken);
        page.Append("<label for=\"email\">Email</label>\n")
            .Append("<input id=\"email\" name=\"email\" type=\"email\" autocomplete=\"username\" required maxlength=\"254\"")
            .Append(email is null ? " autofocus" : $" value=\"{html.Encode(email)}\"").Append(">\n")
            .Append("<label for=\"password\">Password</label>\n")
            .Append("<input id=\"password\" name=\"password\" type=\"password\" autocomplete=\"current-password\" required maxlength=\"256\"")
            .Append(email is null ? string.Empty : " autofocus").Append(">\n")
            .Append("<button type=\"submit\">Sign in</button>\n")
            .Append("</form>\n</main>\n</body>\n</html>\n");
        return page.ToString();
    }

    private static void Hidden(StringBuilder page, HtmlEncoder html, string name, string value) =>
        page.Append("<input type=\"hidden\" name=\"").Append(html.Encode(name)).Append("\" value=\"")
            .Append(html.Encode(value)).Append("\">\n");
}
