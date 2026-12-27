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
        h2{font-size:1.1rem;margin:2rem 0 .5rem}
        textarea{width:100%;min-height:8rem;padding:.7rem;font:inherit;border:1px solid #c5c9d0;border-radius:8px}
        input{width:100%;padding:.7rem;font-size:1rem;border:1px solid #c5c9d0;border-radius:8px}
        button{width:100%;margin-top:1.5rem;padding:.8rem;font-size:1rem;font-weight:600;border:0;border-radius:8px;background:#1f5fd6;color:#fff}
        p.message{margin:0 0 1rem;padding:.75rem;border-radius:8px;background:#fdecec;color:#8a1c1c}
        fieldset{border:0;margin:0;padding:0}
        label.device{display:flex;gap:.75rem;align-items:flex-start;font-weight:400;margin:.5rem 0;padding:.75rem;border:1px solid #c5c9d0;border-radius:8px}
        label.device input{width:auto;margin-top:.2rem}
        button.secondary{margin-top:.75rem;background:#fff;color:#1f5fd6;border:1px solid #1f5fd6}
        button.provider{margin-top:0;background:#fff;color:#1b1d21;border:1px solid #c5c9d0}
        p.divider{margin:1.5rem 0 1rem;text-align:center;color:#5b616b}
        button.provider+button.provider{margin-top:.75rem}
        button.apple{background:#000;color:#fff;border-color:#000}
        button.link{width:auto;margin-top:1rem;padding:0;background:none;color:#1f5fd6;font-weight:400;text-decoration:underline}
        """;

    /// <summary>
    /// The Content-Security-Policy for the page. Only the page's own style block may apply, identified by its hash,
    /// and the page cannot be framed, change its base address or load anything.
    /// </summary>
    public static readonly string ContentSecurityPolicy =
        $"default-src 'none'; style-src 'sha256-{Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(Style)))}'; "
        + "base-uri 'none'; frame-ancestors 'none'";

    /// <summary>Renders the sign-in form.</summary>
    /// <param name="action">Where the form posts: the authorization endpoint, without a query string.</param>
    /// <param name="parameters">
    /// The authorization request's parameters, repeated as hidden fields so the token server validates the posted
    /// request again.
    /// </param>
    /// <param name="antiforgeryField">The anti-forgery form field name.</param>
    /// <param name="antiforgeryToken">The anti-forgery request token.</param>
    /// <param name="login">The email address or phone number to fill in, or null.</param>
    /// <param name="message">A message for the person, or null.</param>
    /// <param name="google">Whether to offer Google sign-in, in a second form that posts no typed values.</param>
    /// <param name="apple">Whether to offer Apple sign-in, in the same second form.</param>
    public static string Render(string action, IReadOnlyCollection<KeyValuePair<string, string>> parameters,
        string antiforgeryField, string antiforgeryToken, string? login, string? message, bool google, bool apple)
    {
        var html = HtmlEncoder.Default;
        var page = Start(html, "Sign in to WeCan", message);
        page.Append("<form method=\"post\" action=\"").Append(html.Encode(action)).Append("\" novalidate>\n");
        foreach (var (name, value) in parameters)
        {
            Hidden(page, html, name, value);
        }

        Hidden(page, html, antiforgeryField, antiforgeryToken);
        // A plain text field, because a phone number is not an email address. The hint asks for the country code.
        page.Append("<label for=\"login\">Email or phone number</label>\n")
            .Append("<input id=\"login\" name=\"login\" type=\"text\" autocomplete=\"username\" autocapitalize=\"none\"")
            .Append(" spellcheck=\"false\" required maxlength=\"254\" placeholder=\"you@example.com or +977 98…\"")
            .Append(login is null ? " autofocus" : $" value=\"{html.Encode(login)}\"").Append(">\n")
            .Append("<label for=\"password\">Password</label>\n")
            .Append("<input id=\"password\" name=\"password\" type=\"password\" autocomplete=\"current-password\" required maxlength=\"256\"")
            .Append(login is null ? string.Empty : " autofocus").Append(">\n")
            .Append("<button type=\"submit\">Sign in</button>\n")
            // Posts the typed email or phone number back to the app, which runs the reset on its own screens.
            .Append("<button type=\"submit\" name=\"action\" value=\"forgot-password\" class=\"link\" formnovalidate>Forgot password?</button>\n");
        if (google || apple)
        {
            // A form of its own, so choosing a provider never sends what was typed above. It repeats the request so
            // the token server validates it again before the browser leaves for the provider.
            page.Append("</form>\n<p class=\"divider\">or</p>\n<form method=\"post\" action=\"")
                .Append(html.Encode(action)).Append("\">\n");
            foreach (var (name, value) in parameters)
            {
                Hidden(page, html, name, value);
            }

            Hidden(page, html, antiforgeryField, antiforgeryToken);
            if (google)
            {
                page.Append("<button type=\"submit\" name=\"provider\" value=\"google\" class=\"provider\">Continue with Google</button>\n");
            }

            if (apple)
            {
                page.Append("<button type=\"submit\" name=\"provider\" value=\"apple\" class=\"provider apple\">Continue with Apple</button>\n");
            }
        }

        return End(page);
    }

    /// <summary>Renders a page with a title and one sentence, for a browser that has no request to continue.</summary>
    /// <param name="title">The page title.</param>
    /// <param name="text">What the person can do next.</param>
    public static string RenderNotice(string title, string text)
    {
        var html = HtmlEncoder.Default;
        var page = Start(html, title, message: null);
        page.Append("<p>").Append(html.Encode(text)).Append("</p>\n");
        return page.Append("</main>\n</body>\n</html>\n").ToString();
    }

    /// <summary>Renders the choice of a device to sign out, shown when five devices are already signed in.</summary>
    /// <param name="action">Where the form posts: the authorization endpoint, without a query string.</param>
    /// <param name="parameters">The authorization request's parameters, repeated as hidden fields.</param>
    /// <param name="antiforgeryField">The anti-forgery form field name.</param>
    /// <param name="antiforgeryToken">The anti-forgery request token.</param>
    /// <param name="selectionToken">The single-use token for this choice.</param>
    /// <param name="devices">The signed-in devices: identifier, kind, sign-in time and last use.</param>
    public static string RenderDeviceChoice(string action, IEnumerable<KeyValuePair<string, string>> parameters,
        string antiforgeryField, string antiforgeryToken, string selectionToken,
        IEnumerable<(Guid Id, string Label, DateTimeOffset SignedInAt, DateTimeOffset LastUsedAt)> devices)
    {
        var html = HtmlEncoder.Default;
        var page = Start(html, "Too many devices", message: null);
        page.Append("<p>You're signed in on the most devices allowed. Choose one to sign out, and this device takes its place.</p>\n")
            .Append("<form method=\"post\" action=\"").Append(html.Encode(action)).Append("\">\n");
        foreach (var (name, value) in parameters)
        {
            Hidden(page, html, name, value);
        }

        Hidden(page, html, antiforgeryField, antiforgeryToken);
        Hidden(page, html, "selection", selectionToken);
        page.Append("<fieldset>\n<legend>Signed-in devices</legend>\n");
        var first = true;
        foreach (var (id, label, signedInAt, lastUsedAt) in devices)
        {
            page.Append("<label class=\"device\"><input type=\"radio\" name=\"session\" value=\"")
                .Append(id.ToString("D")).Append(first ? "\" required checked>" : "\" required>")
                .Append("<span><strong>").Append(html.Encode(label)).Append("</strong><br>Signed in ")
                .Append(Date(signedInAt)).Append(" · last used ").Append(Date(lastUsedAt)).Append("</span></label>\n");
            first = false;
        }

        page.Append("</fieldset>\n")
            .Append("<button type=\"submit\" name=\"action\" value=\"replace\">Sign out that device and continue</button>\n")
            .Append("<button type=\"submit\" name=\"action\" value=\"cancel\" class=\"secondary\" formnovalidate>Cancel</button>\n");
        return End(page);
    }

    /// <summary>
    /// Renders the choice shown after a correct sign-in to an account pending deletion: keep the account, or leave the
    /// deletion as it is. Signing in alone never cancels a deletion.
    /// </summary>
    /// <param name="action">Where the form posts: the authorization endpoint, without a query string.</param>
    /// <param name="parameters">The authorization request's parameters, repeated as hidden fields.</param>
    /// <param name="antiforgeryField">The anti-forgery form field name.</param>
    /// <param name="antiforgeryToken">The anti-forgery request token.</param>
    /// <param name="cancelToken">The single-use token for this choice.</param>
    /// <param name="deletesAt">When the deletion completes.</param>
    public static string RenderDeletionChoice(string action, IEnumerable<KeyValuePair<string, string>> parameters,
        string antiforgeryField, string antiforgeryToken, string cancelToken, DateTimeOffset deletesAt)
    {
        var html = HtmlEncoder.Default;
        var page = Start(html, "This account will be deleted", message: null);
        page.Append("<p>You asked to delete this WeCan account. It will be deleted on <strong>")
            .Append(Date(deletesAt)).Append("</strong>.</p>\n")
            .Append("<p>Keep the account to cancel the deletion and sign in. Otherwise nothing changes.</p>\n")
            .Append("<form method=\"post\" action=\"").Append(html.Encode(action)).Append("\">\n");
        foreach (var (name, value) in parameters)
        {
            Hidden(page, html, name, value);
        }

        Hidden(page, html, antiforgeryField, antiforgeryToken);
        Hidden(page, html, "deletion", cancelToken);
        page.Append("<button type=\"submit\" name=\"action\" value=\"keep-account\">Keep my account</button>\n")
            .Append("<button type=\"submit\" name=\"action\" value=\"keep-deletion\" class=\"secondary\">Continue with deletion</button>\n");
        return End(page);
    }

    /// <summary>
    /// The page for a correct sign-in to a deactivated account: the choice to reactivate it, or to leave it
    /// deactivated.
    /// </summary>
    public static string RenderReactivationChoice(string action, IEnumerable<KeyValuePair<string, string>> parameters,
        string antiforgeryField, string antiforgeryToken, string reactivationToken)
    {
        var html = HtmlEncoder.Default;
        var page = Start(html, "This account is deactivated", message: null);
        page.Append("<p>You deactivated this WeCan account. Reactivate it to sign in and use it again.</p>\n")
            .Append("<form method=\"post\" action=\"").Append(html.Encode(action)).Append("\">\n");
        foreach (var (name, value) in parameters)
        {
            Hidden(page, html, name, value);
        }

        Hidden(page, html, antiforgeryField, antiforgeryToken);
        Hidden(page, html, "reactivation", reactivationToken);
        page.Append("<button type=\"submit\" name=\"action\" value=\"reactivate\">Reactivate my account</button>\n")
            .Append("<button type=\"submit\" name=\"action\" value=\"stay-deactivated\" class=\"secondary\">Not now</button>\n");
        return End(page);
    }

    internal static StringBuilder Start(HtmlEncoder html, string title, string? message)
    {
        var page = new StringBuilder(2048);
        page.Append("""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="referrer" content="no-referrer">
            <title>
            """).Append(html.Encode(title)).Append("""
            </title>
            <style>
            """).Append(Style).Append("""
            </style>
            </head>
            <body>
            <main>
            <h1>
            """).Append(html.Encode(title)).Append("</h1>\n");
        if (message is not null)
        {
            page.Append("<p class=\"message\" role=\"alert\">").Append(html.Encode(message)).Append("</p>\n");
        }

        return page;
    }

    internal static string End(StringBuilder page) => page.Append("</form>\n</main>\n</body>\n</html>\n").ToString();

    // Dates only, in UTC and an invariant format, so the page needs no script or time zone.
    internal static string Date(DateTimeOffset value) =>
        value.UtcDateTime.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

    internal static void Hidden(StringBuilder page, HtmlEncoder html, string name, string value) =>
        page.Append("<input type=\"hidden\" name=\"").Append(html.Encode(name)).Append("\" value=\"")
            .Append(html.Encode(value)).Append("\">\n");
}
