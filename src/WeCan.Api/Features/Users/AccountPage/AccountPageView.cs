using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using WeCan.Api.Features.Login;
using WeCan.Application.Features.Users.AccountPage;

namespace WeCan.Api.Features.Users.AccountPage;

/// <summary>
/// Renders the account page in the look of the sign-in page, with the same rules: every value is HTML-encoded, and the
/// page loads nothing.
/// </summary>
internal static class AccountPageView
{
    /// <summary>Where the page lives, below the path base. Google Play and the app link to it.</summary>
    public const string Path = "/account";

    private const string Title = "Your WeCan account";

    /// <summary>Renders the first page, where a person proves who they are.</summary>
    /// <param name="path">The address of the page, with the path base.</param>
    /// <param name="field">The anti-forgery form field name.</param>
    /// <param name="token">The anti-forgery request token.</param>
    /// <param name="message">A message for the person, or null.</param>
    /// <param name="google">Whether to offer Google.</param>
    /// <param name="apple">Whether to offer Apple.</param>
    public static string RenderStart(string path, string field, string token, string? message, bool google, bool apple)
    {
        var html = HtmlEncoder.Default;
        var page = SignInPageView.Start(html, Title, message);
        page.Append("<p>Here you can delete your account without the app. If it is suspended or banned, you also see why, and can ask our team to look at it again. First show us that it is yours.</p>\n");
        Form(page, html, path, field, token);
        page.Append("<label for=\"login\">Email or phone number</label>\n")
            .Append("<input id=\"login\" name=\"login\" type=\"text\" autocomplete=\"username\" autocapitalize=\"none\" spellcheck=\"false\" required maxlength=\"254\" placeholder=\"you@example.com or +977 98…\">\n")
            .Append("<label for=\"password\">Password</label>\n")
            .Append("<input id=\"password\" name=\"password\" type=\"password\" autocomplete=\"current-password\" required maxlength=\"256\">\n")
            .Append("<button type=\"submit\">Continue</button>\n</form>\n");
        if (google || apple)
        {
            page.Append("<p class=\"divider\">or</p>\n");
            Form(page, html, path, field, token);
            if (google)
            {
                page.Append("<button type=\"submit\" name=\"provider\" value=\"google\" class=\"provider\">Continue with Google</button>\n");
            }

            if (apple)
            {
                page.Append("<button type=\"submit\" name=\"provider\" value=\"apple\" class=\"provider apple\">Continue with Apple</button>\n");
            }

            page.Append("</form>\n");
        }

        page.Append("<h2>Forgot your password?</h2>\n");
        Form(page, html, path + "/code", field, token);
        page.Append("<label for=\"contact\">Email or phone number</label>\n")
            .Append("<input id=\"contact\" name=\"login\" type=\"text\" autocomplete=\"username\" autocapitalize=\"none\" spellcheck=\"false\" required maxlength=\"254\">\n")
            .Append("<button type=\"submit\" class=\"secondary\">Send me a code</button>\n</form>\n");
        return Close(page);
    }

    /// <summary>Renders the field for the code. The page is the same whether or not an account has the contact.</summary>
    public static string RenderCode(string path, string field, string token, Guid codeId, string? contact,
        string? message)
    {
        var html = HtmlEncoder.Default;
        var page = SignInPageView.Start(html, "Enter the code", message);
        if (contact is not null)
        {
            page.Append("<p>If an account uses ").Append(html.Encode(contact))
                .Append(", we sent it a code with six digits. It works for 10 minutes.</p>\n");
        }

        Form(page, html, path + "/code/check", field, token);
        SignInPageView.Hidden(page, html, "request", codeId.ToString("D"));
        page.Append("<label for=\"code\">Code</label>\n")
            .Append("<input id=\"code\" name=\"code\" type=\"text\" inputmode=\"numeric\" autocomplete=\"one-time-code\" required maxlength=\"6\" autofocus>\n")
            .Append("<button type=\"submit\">Continue</button>\n</form>\n");
        return Close(page);
    }

    /// <summary>Renders the account of a person who proved who they are.</summary>
    /// <param name="path">The address of the page, with the path base.</param>
    /// <param name="field">The anti-forgery form field name.</param>
    /// <param name="token">The anti-forgery request token.</param>
    /// <param name="visit">What to show, and the proof for the next step.</param>
    /// <param name="message">A message for the person, or null.</param>
    public static string Render(string path, string field, string token, AccountPageVisit visit, string? message)
    {
        var html = HtmlEncoder.Default;
        var standing = visit.Standing;
        var page = SignInPageView.Start(html, standing switch
        {
            { Restriction.EndsAt: not null } => "This account is suspended",
            { Restriction: not null } => "This account is banned",
            _ => Title
        }, message);
        if (standing.Restriction is { } restriction)
        {
            Restriction(page, html, path, field, token, visit.Token, restriction);
        }

        if (standing.DeletesAt is { } deletesAt)
        {
            page.Append("<h2>This account will be deleted</h2>\n<p>You asked to delete it. That happens on <strong>")
                .Append(SignInPageView.Date(deletesAt)).Append("</strong>. Until then you can change your mind.</p>\n");
            Step(page, html, path + "/deletion/cancellation", field, token, visit.Token);
            page.Append("<button type=\"submit\" class=\"secondary\">Keep my account</button>\n</form>\n");
        }
        else if (standing.MayDelete)
        {
            page.Append("<h2>Delete this account</h2>\n<p>You are signed out everywhere at once. After 30 days your profile, photos, messages and everything else that belongs to you is deleted for good. Until then you can come back here and change your mind. Records of reports and decisions of our team stay as long as our privacy policy says.</p>\n");
            Step(page, html, path + "/deletion", field, token, visit.Token);
            page.Append("<label class=\"device\"><input type=\"checkbox\" name=\"confirm\" value=\"yes\" required><span>I understand, and want to delete my account.</span></label>\n")
                .Append("<button type=\"submit\" class=\"secondary\">Delete my account</button>\n</form>\n");
        }

        return Close(page);
    }

    /// <summary>The rule in words that fit after "it broke our rule on".</summary>
    private static string RuleText(string code) => code switch
    {
        "harassment" => "harassment",
        "impersonation" => "pretending to be somebody else",
        "scam" => "scams and asking for money",
        "unsafe_activity" => "putting people in danger",
        "objectionable_content" => "objectionable content",
        "under_age" => "the minimum age of 18",
        "child_abuse" => "protecting children",
        "threat" => "threats",
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Unknown rule.")
    };

    private static void Restriction(StringBuilder page, HtmlEncoder html, string path, string field, string token,
        string visit, OwnRestriction restriction)
    {
        page.Append("<p>Our team found that this account broke our rule on <strong>")
            .Append(html.Encode(RuleText(restriction.RuleCode))).Append("</strong>. ");
        // Stated in UTC because the page needs no script to know the reader's time zone.
        page.Append(restriction.EndsAt is { } endsAt
            ? $"You cannot use WeCan until <strong>{endsAt.UtcDateTime.ToString("d MMM yyyy 'at' HH:mm 'UTC'",
                CultureInfo.InvariantCulture)}</strong>. Nothing was deleted."
            : "You cannot use WeCan any more.");
        page.Append("</p>\n<h2>Do you think this is a mistake?</h2>\n");
        if (restriction.AppealWaits)
        {
            page.Append("<p>You asked us to look at it again. A person on our team will read it. Come back to this page to see the answer.</p>\n");
        }
        else if (!restriction.MayAppeal)
        {
            page.Append("<p>Our team looked at it again after your appeal. The decision stays.</p>\n");
        }
        else
        {
            page.Append("<p>Tell us why. A person on our team reads it. You can write once, so include everything that matters.</p>\n");
            Step(page, html, path + "/appeal", field, token, visit);
            page.Append("<label for=\"text\">Your message</label>\n")
                .Append("<textarea id=\"text\" name=\"text\" required maxlength=\"1000\"></textarea>\n")
                .Append("<button type=\"submit\">Send</button>\n</form>\n");
        }
    }

    private static void Form(StringBuilder page, HtmlEncoder html, string action, string field, string token)
    {
        page.Append("<form method=\"post\" action=\"").Append(html.Encode(action)).Append("\">\n");
        SignInPageView.Hidden(page, html, field, token);
    }

    private static void Step(StringBuilder page, HtmlEncoder html, string action, string field, string token,
        string visit)
    {
        Form(page, html, action, field, token);
        SignInPageView.Hidden(page, html, "visit", visit);
    }

    private static string Close(StringBuilder page) => page.Append("</main>\n</body>\n</html>\n").ToString();
}
