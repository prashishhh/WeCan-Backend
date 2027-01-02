using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;

namespace WeCan.Api.Features.Login;

/// <summary>
/// Renders the sign-in page as a small, self-contained HTML document. Every value written into the page is
/// HTML-encoded, and the page loads nothing else: no scripts, image files, fonts or external styles. Its drawings are
/// inline (<see cref="SignInPageArtwork"/>).
/// </summary>
internal static class SignInPageView
{
    private const string Style = """
        *{box-sizing:border-box}
        body{margin:0;font:400 1.0625rem/1.45 -apple-system,system-ui,"Segoe UI",Roboto,sans-serif;background:#f5f5f7;color:#0e121b;-webkit-text-size-adjust:100%}
        main{max-width:420px;margin:0 auto;padding:1.75rem 1.25rem 2rem}
        h1{font-size:1.75rem;line-height:1.2;font-weight:600;letter-spacing:-.02em;margin:0 0 .75rem}
        h2{font-size:1.1rem;margin:2rem 0 .5rem}
        p.lead{margin:0 0 .6rem;color:#6e6e73}
        svg.mark{display:block;margin:0 0 1.75rem}
        label{display:block;font-size:.8125rem;font-weight:500;margin:0 0 .5rem}
        input,textarea{width:100%;padding:.9rem 1.25rem;font:inherit;color:inherit;background:#fff;border:1px solid #86868b;border-radius:12px;-webkit-appearance:none;appearance:none}
        textarea{min-height:8rem}
        input::placeholder{color:#6e6e73;opacity:1}
        input:focus,textarea:focus{outline:0;border-color:#062966;box-shadow:0 0 0 1px #062966}
        input:not([type=hidden])+label{margin-top:1rem}
        button{display:flex;align-items:center;justify-content:center;gap:.6rem;width:100%;min-height:52px;margin-top:1.5rem;padding:.6rem 1.25rem;font:inherit;font-weight:600;border:0;border-radius:999px;background:#0e121b;color:#fff;cursor:pointer;-webkit-tap-highlight-color:transparent}
        button:active{opacity:.7}
        button:focus-visible{outline:3px solid #7da4e8;outline-offset:2px}
        button.secondary{background:#e8e8ed;color:#0e121b;margin-top:.75rem}
        button.provider{background:#fff;color:#1f1f1f;border:1px solid #747775;margin-top:.75rem;padding:0 1.25rem}
        button.apple{gap:0;color:#000}
        form>button.provider:first-of-type{margin-top:0}
        button.link{width:auto;min-height:44px;margin:0;padding:0 .25rem;background:none;color:#062966}
        form.fields{display:flex;flex-direction:column}
        form.fields button.link{order:1;align-self:flex-end;margin-top:.25rem}
        form.fields button.submit{order:2;margin-top:.5rem}
        form.confirm{margin-top:1.5rem}
        form.confirm input+button.submit{margin-top:1.5rem}
        p.message{margin:0 0 1.25rem;padding:.8rem 1rem;font-size:.9375rem;border-radius:12px;background:#fdecec;color:#8a1c1c}
        p.divider{display:flex;align-items:center;gap:1rem;margin:1.5rem 0 1.25rem;font-size:.8125rem;color:#6e6e73}
        p.divider::before,p.divider::after{content:"";flex:1;height:1px;background:#d2d2d7}
        fieldset{border:0;margin:0;padding:0}
        label.device{display:flex;gap:.75rem;align-items:flex-start;font-size:1rem;font-weight:400;margin:.5rem 0;padding:.9rem 1rem;background:#fff;border:1px solid #d2d2d7;border-radius:12px}
        label.device input{width:auto;margin-top:.25rem;-webkit-appearance:auto;appearance:auto;box-shadow:none}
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
        var page = Open(html, "Sign in to WeCan");
        page.Append("<main>\n<h1>Welcome back</h1>\n<p class=\"lead\">Sign in to</p>\n")
            .Append(SignInPageArtwork.Wordmark).Append('\n');
        Message(page, html, message);
        page.Append("<form method=\"post\" action=\"").Append(html.Encode(action)).Append("\" class=\"fields\" novalidate>\n");
        foreach (var (name, value) in parameters)
        {
            Hidden(page, html, name, value);
        }

        Hidden(page, html, antiforgeryField, antiforgeryToken);
        LoginFields(page, html, login);
        // The first button of the form, because the keyboard's Go key presses the first one. The style moves
        // "Forgot password?" above it.
        page.Append("<button type=\"submit\" class=\"submit\">Sign in</button>\n")
            // Posts the typed email or phone number back to the app, which runs the reset on its own screens.
            .Append("<button type=\"submit\" name=\"action\" value=\"forgot-password\" class=\"link\" formnovalidate>Forgot password?</button>\n");
        ProviderForm(page, html, action, parameters, antiforgeryField, antiforgeryToken, google, apple);
        return End(page);
    }

    /// <summary>
    /// Renders the page that confirms who is using a signed-in device: the sign-in fields without "Forgot password?",
    /// and a way back to the app.
    /// </summary>
    /// <param name="action">Where the form posts: the authorization endpoint, without a query string.</param>
    /// <param name="parameters">The authorization request's parameters, repeated as hidden fields.</param>
    /// <param name="antiforgeryField">The anti-forgery form field name.</param>
    /// <param name="antiforgeryToken">The anti-forgery request token.</param>
    /// <param name="login">The email address or phone number to fill in, or null.</param>
    /// <param name="message">A message for the person, or null.</param>
    /// <param name="google">Whether to offer Google.</param>
    /// <param name="apple">Whether to offer Apple.</param>
    public static string RenderConfirmation(string action, IReadOnlyCollection<KeyValuePair<string, string>> parameters,
        string antiforgeryField, string antiforgeryToken, string? login, string? message, bool google, bool apple)
    {
        var html = HtmlEncoder.Default;
        var page = Start(html, "Confirm it's you", message);
        page.Append("<p class=\"lead\">To continue in the app, use the WeCan account you're signed in to on this device.</p>\n")
            .Append("<form method=\"post\" action=\"").Append(html.Encode(action)).Append("\" class=\"fields confirm\" novalidate>\n");
        foreach (var (name, value) in parameters)
        {
            Hidden(page, html, name, value);
        }

        Hidden(page, html, antiforgeryField, antiforgeryToken);
        LoginFields(page, html, login);
        page.Append("<button type=\"submit\" class=\"submit\">Confirm</button>\n")
            .Append("<button type=\"submit\" name=\"action\" value=\"cancel\" class=\"submit secondary\" formnovalidate>Cancel</button>\n");
        ProviderForm(page, html, action, parameters, antiforgeryField, antiforgeryToken, google, apple);
        return End(page);
    }

    private static void LoginFields(StringBuilder page, HtmlEncoder html, string? login)
    {
        // A plain text field, because a phone number is not an email address. The hint asks for the country code.
        page.Append("<label for=\"login\">Email or phone number</label>\n")
            .Append("<input id=\"login\" name=\"login\" type=\"text\" autocomplete=\"username\" autocapitalize=\"none\"")
            .Append(" spellcheck=\"false\" required maxlength=\"254\" placeholder=\"you@example.com or +977 98…\"")
            .Append(login is null ? " autofocus" : $" value=\"{html.Encode(login)}\"").Append(">\n")
            .Append("<label for=\"password\">Password</label>\n")
            .Append("<input id=\"password\" name=\"password\" type=\"password\" autocomplete=\"current-password\" required maxlength=\"256\"")
            .Append(login is null ? string.Empty : " autofocus").Append(">\n");
    }

    private static void ProviderForm(StringBuilder page, HtmlEncoder html, string action,
        IReadOnlyCollection<KeyValuePair<string, string>> parameters, string antiforgeryField, string antiforgeryToken,
        bool google, bool apple)
    {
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
            ProviderButtons(page, google, apple);
        }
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

    /// <summary>Starts a page whose heading is its title, with an optional message below it.</summary>
    internal static StringBuilder Start(HtmlEncoder html, string title, string? message)
    {
        var page = Open(html, title);
        page.Append("<main>\n<h1>").Append(html.Encode(title)).Append("</h1>\n");
        Message(page, html, message);
        return page;
    }

    /// <summary>
    /// Adds the buttons of the configured providers. Their colors and logos follow Apple's and Google's button rules:
    /// a white button with a thin border, never a color of the app.
    /// </summary>
    internal static void ProviderButtons(StringBuilder page, bool google, bool apple)
    {
        if (apple)
        {
            page.Append("<button type=\"submit\" name=\"provider\" value=\"apple\" class=\"provider apple\">")
                .Append(SignInPageArtwork.AppleLogo).Append("Continue with Apple</button>\n");
        }

        if (google)
        {
            page.Append("<button type=\"submit\" name=\"provider\" value=\"google\" class=\"provider\">")
                .Append(SignInPageArtwork.GoogleLogo).Append("Continue with Google</button>\n");
        }
    }

    /// <summary>Writes the head of the document and opens its body.</summary>
    private static StringBuilder Open(HtmlEncoder html, string title)
    {
        var page = new StringBuilder(8192);
        return page.Append("""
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

            """);
    }

    private static void Message(StringBuilder page, HtmlEncoder html, string? message)
    {
        if (message is not null)
        {
            page.Append("<p class=\"message\" role=\"alert\">").Append(html.Encode(message)).Append("</p>\n");
        }
    }

    internal static string End(StringBuilder page) => page.Append("</form>\n</main>\n</body>\n</html>\n").ToString();

    // Dates only, in UTC and an invariant format, so the page needs no script or time zone.
    internal static string Date(DateTimeOffset value) =>
        value.UtcDateTime.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

    internal static void Hidden(StringBuilder page, HtmlEncoder html, string name, string value) =>
        page.Append("<input type=\"hidden\" name=\"").Append(html.Encode(name)).Append("\" value=\"")
            .Append(html.Encode(value)).Append("\">\n");
}
