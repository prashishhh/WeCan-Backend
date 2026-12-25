using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountPageApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SendAccountCode: the code goes to the account's own contact only, and the page never says whether one exists.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SendAccountCodeTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        var (email, userId) = await PasswordResetApi.AccountAsync(api);
        await BannedAsync(manager, userId);
        using var browser = api.Browser();

        using var sent = await SubmitAsync(browser, await OpenAsync(browser), Codes, ("login", email));

        var html = await HtmlAsync(sent);
        Assert.True(Offers(html, CodeCheck));
        Assert.DoesNotContain(email, html, StringComparison.OrdinalIgnoreCase);
        Assert.Matches("^[0-9]{6}$", await PasswordResetApi.EmailedCodeAsync(api.Registration, email));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        using var browser = api.Browser();
        var start = await OpenAsync(browser);
        using (var nobody = await SubmitAsync(browser, start, Codes, ("login", RegistrationApi.NewAddress())))
        {
            Assert.True(Offers(await HtmlAsync(nobody), CodeCheck));
        }

        await PasswordResetApi.SettleAsync();
        Assert.Empty(api.Registration.Sender.ResetCodes);

        using (var unusable = await SubmitAsync(browser, start, Codes, ("login", "nobody")))
        {
            Assert.Contains("Enter an email address", await HtmlAsync(unusable, HttpStatusCode.BadRequest),
                StringComparison.Ordinal);
        }

        using var foreign = await browser.PostAsync(new Uri(Codes, UriKind.Relative),
            new FormUrlEncodedContent([new("login", RegistrationApi.NewAddress())]));
        await ExpiredAsync(foreign);
    }
}
