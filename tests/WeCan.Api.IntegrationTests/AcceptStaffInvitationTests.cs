using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>AcceptStaffInvitation: the password rules, the first code, and one use only.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AcceptStaffInvitationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (id, email, token) = await InvitedAsync(api, StaffRole.Staff);
        using var browser = Browser(api);
        var secret = await SetUpAsync(api, browser, token);
        Assert.Equal(2, await OwnerScalarAsync<short>("SELECT status FROM wecan.staff_accounts WHERE id = $1", id));

        // Using it signs nobody in, and the code that proved the app does not sign in either.
        using (var used = await SignInAsync(browser, email, Code(api, secret)))
        {
            await AssertProblemAsync(used, HttpStatusCode.Unauthorized, "invalid_credentials");
        }

        await SignInAgainAsync(api, browser, email, secret);

        // The link is used up, for opening as well.
        using var opened = await PostAsync(browser, OpenInvitation, new JsonObject { ["token"] = token });
        await AssertProblemAsync(opened, HttpStatusCode.BadRequest, "invalid_or_expired_invitation");
        using var accepted = await AcceptAsync(browser, token, StrongPassword, Code(api, secret));
        await AssertProblemAsync(accepted, HttpStatusCode.BadRequest, "invalid_or_expired_invitation");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        using var browser = Browser(api);
        var (_, _, token) = await InvitedAsync(api, StaffRole.Staff);
        using (var unopened = await AcceptAsync(browser, token, StrongPassword, "123456"))
        {
            await AssertProblemAsync(unopened, HttpStatusCode.BadRequest, "invalid_or_expired_invitation");
        }

        using var opened = await PostAsync(browser, OpenInvitation, new JsonObject { ["token"] = token });
        var secret = ReadSecret((await RegistrationApi.ReadObjectAsync(opened))["authenticatorSecret"]!.GetValue<string>());
        var code = Code(api, secret);
        foreach (var (password, typed, problem) in new[]
        {
            ("too short", code, "password_too_short"),
            ("", code, "password_too_short"),
            (new string('a', 129), code, "password_too_long"),
            (new string('a', 300), code, "password_too_long"),
            (StrongPassword, "000000", "invalid_code"),
            (StrongPassword, "", "invalid_code")
        })
        {
            using var refused = await AcceptAsync(browser, token, password, typed);
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, problem);
        }

        // None of these mistakes used the invitation up.
        using var accepted = await AcceptAsync(browser, token, StrongPassword, code);
        Assert.Equal(HttpStatusCode.NoContent, accepted.StatusCode);
    }

    [Fact]
    public async Task AnInvitationWorksOnceAsync()
    {
        await using var api = new SignInApi();
        using var browser = Browser(api);
        var (id, _, token) = await InvitedAsync(api, StaffRole.Staff);
        using var opened = await PostAsync(browser, OpenInvitation, new JsonObject { ["token"] = token });
        var secret = ReadSecret((await RegistrationApi.ReadObjectAsync(opened))["authenticatorSecret"]!.GetValue<string>());
        var uses = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => AcceptAsync(browser, token, StrongPassword, Code(api, secret))));
        Assert.Single(uses, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Single(await ActionsAsync(id));
        foreach (var response in uses)
        {
            response.Dispose();
        }
    }

    private static Task<HttpResponseMessage> AcceptAsync(HttpClient browser, string token, string password, string code) =>
        PostAsync(browser, AcceptInvitation, new JsonObject
        {
            ["token"] = token,
            ["password"] = password,
            ["code"] = code
        });
}
