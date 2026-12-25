using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountPageApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>KeepAccountOnPage: a person changes their mind, and a restriction outlives the detour.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class KeepAccountOnPageTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        using var browser = api.Browser();

        var (email, userId) = await api.RegisterAsync();
        await AccountDeletionApi.ScheduleAsync(api.Registration, email);
        Assert.Contains("Open the WeCan app to sign in", await KeptAsync(browser, email), StringComparison.Ordinal);
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(api.Registration, userId));

        // Deleting and keeping the account is no way out of a ban.
        await BannedAsync(manager, userId);
        using (var deleted = await SubmitAsync(browser, await ProvenAsync(browser, email), Deletion, ("confirm", "yes")))
        {
            await HtmlAsync(deleted);
        }

        Assert.Contains("still in force", await KeptAsync(browser, email), StringComparison.Ordinal);
        Assert.Equal(6, await AccountDeletionApi.StatusAsync(api.Registration, userId));
        using var signIn = await SignInApi.SignInAsync(browser, email);
        Assert.Equal(HttpStatusCode.Forbidden, signIn.StatusCode);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (email, userId) = await api.RegisterAsync();
        await AccountDeletionApi.ScheduleAsync(api.Registration, email);
        using var browser = api.Browser();
        var html = await ProvenAsync(browser, email);
        await AssertProofNeededAsync(browser, html, Cancellation);
        Assert.Equal(4, await AccountDeletionApi.StatusAsync(api.Registration, userId));

        // The visit of an account that nobody deletes keeps nothing.
        var (other, otherId) = await api.RegisterAsync();
        var visit = SignInApi.HiddenFields(await ProvenAsync(browser, other)).First(field => field.Key == "visit");
        var token = SignInApi.HiddenFields(html).First(field => field.Key != "visit");
        using var nothing = await browser.PostAsync(new Uri(Cancellation, UriKind.Relative),
            new FormUrlEncodedContent([token, visit]));
        await ExpiredAsync(nothing);
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(api.Registration, otherId));
        Assert.Equal(4, await AccountDeletionApi.StatusAsync(api.Registration, userId));
    }

    private static async Task<string> KeptAsync(HttpClient browser, string email)
    {
        using var kept = await SubmitAsync(browser, await ProvenAsync(browser, email), Cancellation);
        return await HtmlAsync(kept);
    }
}
