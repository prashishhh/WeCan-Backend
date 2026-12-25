using System.Net;
using System.Text.RegularExpressions;
using Xunit;
using static WeCan.Api.IntegrationTests.ModerationApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Drives the account page on the web as a browser does: it reads the forms and posts them back.</summary>
internal static partial class AccountPageApi
{
    public const string Page = "/account";
    public const string Codes = Page + "/code";
    public const string CodeCheck = Codes + "/check";
    public const string Deletion = Page + "/deletion";
    public const string Cancellation = Deletion + "/cancellation";
    public const string Appeal = Page + "/appeal";

    /// <summary>Opens the page and returns it.</summary>
    public static async Task<string> OpenAsync(HttpClient browser)
    {
        using var response = await browser.GetAsync(new Uri(Page, UriKind.Relative));
        return await HtmlAsync(response);
    }

    /// <summary>Posts the hidden fields of one form of the page, with more fields.</summary>
    public static Task<HttpResponseMessage> SubmitAsync(HttpClient browser, string html, string action,
        params (string Name, string Value)[] fields) =>
        browser.PostAsync(new Uri(action, UriKind.Relative), new FormUrlEncodedContent(
            [.. FormOf(html, action), .. fields.Select(field => KeyValuePair.Create(field.Name, field.Value))]));

    /// <summary>Opens the account with a password and returns its page.</summary>
    public static async Task<string> ProvenAsync(HttpClient browser, string login,
        string password = RegistrationCompletionApi.StrongPassword)
    {
        using var response = await ProveAsync(browser, login, password);
        return await HtmlAsync(response);
    }

    public static async Task<HttpResponseMessage> ProveAsync(HttpClient browser, string login,
        string password = RegistrationCompletionApi.StrongPassword) =>
        await SubmitAsync(browser, await OpenAsync(browser), Page, ("login", login), ("password", password));

    /// <summary>The text of a page, which must be private, never stored and never framed.</summary>
    public static async Task<string> HtmlAsync(HttpResponseMessage response,
        HttpStatusCode status = HttpStatusCode.OK)
    {
        var html = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status, $"Answered {response.StatusCode}: {html}");
        Assert.Equal("text/html", response.Content.Headers.ContentType!.MediaType);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.Contains("default-src 'none'", Assert.Single(response.Headers.GetValues("Content-Security-Policy")),
            StringComparison.Ordinal);
        return html;
    }

    /// <summary>Whether the page has a form that posts to this address.</summary>
    public static bool Offers(string html, string action) =>
        html.Contains($"action=\"{action}\"", StringComparison.Ordinal);

    /// <summary>
    /// Asserts what every step refuses: a form from another site, a browser that never opened the page, and a proof that
    /// was used or never given.
    /// </summary>
    public static async Task AssertProofNeededAsync(HttpClient browser, string html, string action,
        params (string Name, string Value)[] fields)
    {
        using (var foreign = await browser.PostAsync(new Uri(action, UriKind.Relative), new FormUrlEncodedContent(
            [.. FormOf(html, action).Where(field => field.Key == "visit"),
                .. fields.Select(field => KeyValuePair.Create(field.Name, field.Value))])))
        {
            await ExpiredAsync(foreign);
        }

        using (var made = await browser.PostAsync(new Uri(action, UriKind.Relative), new FormUrlEncodedContent(
            [.. FormOf(html, action).Where(field => field.Key != "visit"),
                new("visit", Domain.Features.Login.DeviceSessions.NewSelectionToken()),
                .. fields.Select(field => KeyValuePair.Create(field.Name, field.Value))])))
        {
            await ExpiredAsync(made);
        }
    }

    public static async Task ExpiredAsync(HttpResponseMessage response) =>
        Assert.Contains("This page expired", await HtmlAsync(response, HttpStatusCode.BadRequest),
            StringComparison.Ordinal);

    /// <summary>An appeal against the restriction in force, sent through the page. Returns its identifier.</summary>
    public static async Task<Guid> AppealedAsync(HttpClient browser, string login, string text = "It was not me.")
    {
        using var sent = await SubmitAsync(browser, await ProvenAsync(browser, login), Appeal, ("text", text));
        Assert.Contains("We got your message.", await HtmlAsync(sent), StringComparison.Ordinal);
        return await StaffApi.OwnerScalarAsync<Guid>("SELECT id FROM wecan.appeals ORDER BY id DESC LIMIT 1");
    }

    /// <summary>Suspends an account as staff do.</summary>
    public static Task SuspendedAsync(StaffApi.Person staff, Guid userId) =>
        DecidedAsync(staff.Client, Account(userId, "/suspension"), Suspension());

    public static Task BannedAsync(StaffApi.Person manager, Guid userId) =>
        DecidedAsync(manager.Client, Account(userId, "/ban"), Decision("scam"));

    private static List<KeyValuePair<string, string>> FormOf(string html, string action) =>
        SignInApi.HiddenFields(Forms().Matches(html).Select(form => form.Value)
            .First(form => form.Contains($"action=\"{action}\"", StringComparison.Ordinal)));

    [GeneratedRegex("<form .*?</form>", RegexOptions.Singleline)]
    private static partial Regex Forms();
}
