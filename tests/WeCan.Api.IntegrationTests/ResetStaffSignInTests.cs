using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ResetStaffSignIn: every old way in ends, and a new link follows.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ResetStaffSignInTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        using var member = await StaffAsync(api);
        using var response = await PostAsync(manager.Client, Reset(member.Id), Reason());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await RegistrationApi.ReadObjectAsync(response);
        Assert.True(body["emailSent"]!.GetValue<bool>());
        Assert.Equal("invited", body["member"]!["status"]!.GetValue<string>());

        // The open browser and the old password and code stop working.
        using (var open = await GetAsync(member.Client, CurrentSession))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, open.StatusCode);
        }

        api.Registration.Clock.Advance(NextCode);
        using var browser = Browser(api);
        using (var old = await SignInAsync(browser, member.Email, Code(api, member.Secret)))
        {
            await AssertProblemAsync(old, HttpStatusCode.Unauthorized, "invalid_credentials");
        }

        var secret = await SetUpAsync(api, browser, LinkToken(api, member.Email));
        Assert.NotEqual(member.Secret, secret);
        await SignInAgainAsync(api, browser, member.Email, secret);
        Assert.Equal([4, 5, 2, 4, 5], (await ActionsAsync(member.Id)).Select(action => (int)action.Kind));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (id, _, token) = await InvitedAsync(api, StaffRole.Staff);
        await AssertManagerOnlyAsync(api, client => PostAsync(client, Reset(id), Reason()));

        using var manager = await ManagerAsync(api);
        using (var reason = await PostAsync(manager.Client, Reset(id), Reason(" ")))
        {
            await AssertProblemAsync(reason, HttpStatusCode.BadRequest, "invalid_input");
        }

        using (var unknown = await PostAsync(manager.Client, Reset(Guid.NewGuid()), Reason()))
        {
            await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "not_found");
        }

        // A new invitation replaces the first one.
        using (var reset = await PostAsync(manager.Client, Reset(id), Reason("The email never arrived")))
        {
            Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        }

        using var browser = Browser(api);
        using var replaced = await PostAsync(browser, OpenInvitation, new JsonObject { ["token"] = token });
        await AssertProblemAsync(replaced, HttpStatusCode.BadRequest, "invalid_or_expired_invitation");
    }

    private static string Reset(Guid staffId) => $"{Members}/{staffId}/sign-in-reset";
}
