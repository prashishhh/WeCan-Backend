using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountPageApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>OpenAccountPage: the web page that explains itself, also after a return from Google.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class OpenAccountPageTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using (var api = new SignInApi())
        {
            using var browser = api.Browser();
            var html = await OpenAsync(browser);
            Assert.Contains("delete your account without the app", html, StringComparison.Ordinal);
            Assert.True(Offers(html, Page));
            Assert.True(Offers(html, Codes));
            // Neither provider is set up on this host.
            Assert.DoesNotContain("Continue with", html, StringComparison.Ordinal);
        }

        await using var google = new GoogleSignInApi();
        var person = GoogleSignInApi.NewPerson();
        await google.SignUpAsync(person);
        using var safari = google.Browser();
        var account = await ReturnedAsync(google, safari, person);
        Assert.True(Offers(account, Deletion));
        Assert.DoesNotContain("name=\"password\"", account, StringComparison.Ordinal);

        // The ticket works once.
        Assert.Contains("name=\"password\"", await OpenAsync(safari), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        // A person without an account learns nothing and starts no sign-up.
        await using var google = new GoogleSignInApi();
        var stranger = GoogleSignInApi.NewPerson();
        using var browser = google.Browser();
        var html = await ReturnedAsync(google, browser, stranger);
        Assert.Contains("We found no account", html, StringComparison.Ordinal);
        Assert.False(Offers(html, Deletion));
        Assert.Equal(0, await google.Registration.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE provider_key = $1", stranger.Subject));

        // Without the token server there is no page.
        await using var plain = new RegistrationApi();
        using var client = plain.Host.CreateClient();
        using var missing = await client.GetAsync(new Uri(Page, UriKind.Relative));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    // The whole round trip through Google, from the button on the page back to it.
    private static async Task<string> ReturnedAsync(GoogleSignInApi api, HttpClient browser, FakeGoogle.Person person)
    {
        using var chosen = await SubmitAsync(browser, await OpenAsync(browser), Page, ("provider", "google"));
        Assert.Equal(HttpStatusCode.Redirect, chosen.StatusCode);
        var request = chosen.Headers.Location!;
        using var callback = await GoogleSignInApi.CallbackAsync(browser,
            $"code={Uri.EscapeDataString(api.Google.Approve(request, person))}&state="
            + Uri.EscapeDataString(GoogleSignInApi.State(request)));
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        Assert.Equal(Page, callback.Headers.Location!.OriginalString);
        return await OpenAsync(browser);
    }
}
