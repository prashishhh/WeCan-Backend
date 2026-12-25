using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountPageApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SendAppeal: a suspended or banned person asks the team once to look again.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SendAppealTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var staff = await StaffAsync(api);
        var (email, userId) = await api.RegisterAsync();
        await SuspendedAsync(staff, userId);
        using var browser = api.Browser();

        await AppealedAsync(browser, email, "  <b>It was not me.</b>  ");

        Assert.Equal("<b>It was not me.</b>", await OwnerScalarAsync<string>(
            "SELECT text FROM wecan.appeals WHERE user_id = $1", userId));
        var html = await ProvenAsync(browser, email);
        Assert.Contains("You asked us to look at it again", html, StringComparison.Ordinal);
        Assert.False(Offers(html, Appeal));
        Assert.True(Offers(html, Deletion));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        using var staff = await StaffAsync(api);
        var (email, userId) = await api.RegisterAsync();
        await SuspendedAsync(staff, userId);
        using var browser = api.Browser();
        var html = await ProvenAsync(browser, email);
        await AssertProofNeededAsync(browser, html, Appeal, ("text", "Please look again."));

        using (var empty = await SubmitAsync(browser, html, Appeal, ("text", " ")))
        {
            html = await HtmlAsync(empty, HttpStatusCode.BadRequest);
        }

        using (var lengthy = await SubmitAsync(browser, html, Appeal, ("text", new string('a', 1_001))))
        {
            html = await HtmlAsync(lengthy, HttpStatusCode.BadRequest);
        }

        Assert.Equal(0, await CountAsync(userId));

        // Two windows: the second message changes nothing.
        var second = await ProvenAsync(browser, email);
        using (var first = await SubmitAsync(browser, html, Appeal, ("text", "First")))
        {
            await HtmlAsync(first);
        }

        using (var repeated = await SubmitAsync(browser, second, Appeal, ("text", "Second")))
        {
            Assert.DoesNotContain("We got your message", await HtmlAsync(repeated), StringComparison.Ordinal);
        }

        Assert.Equal(1, await CountAsync(userId));
        Assert.Equal("First", await OwnerScalarAsync<string>(
            "SELECT text FROM wecan.appeals WHERE user_id = $1", userId));

        // An account in good standing has nothing to appeal.
        var (other, otherId) = await api.RegisterAsync();
        var fields = SignInApi.HiddenFields(await ProvenAsync(browser, other))
            .DistinctBy(field => field.Key).Append(new("text", "Hello"));
        using var nothing = await browser.PostAsync(new Uri(Appeal, UriKind.Relative), new FormUrlEncodedContent(fields));
        Assert.DoesNotContain("We got your message", await HtmlAsync(nothing), StringComparison.Ordinal);
        Assert.Equal(0, await CountAsync(otherId));
    }

    private static Task<long> CountAsync(Guid userId) =>
        OwnerScalarAsync<long>("SELECT count(*) FROM wecan.appeals WHERE user_id = $1", userId);
}
