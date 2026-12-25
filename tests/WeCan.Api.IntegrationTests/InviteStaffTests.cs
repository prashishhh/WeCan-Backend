using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>InviteStaff: a manager brings somebody into the team, on record.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class InviteStaffTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        var (_, userId) = await api.RegisterAsync();
        var username = await api.Registration.ScalarAsync<string>("SELECT username FROM wecan.users WHERE id = $1", userId);
        var email = NewStaffAddress();
        using var response = await PostAsync(manager.Client, Members, Invitation(email, username: username));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await RegistrationApi.ReadObjectAsync(response);
        Assert.True(body["emailSent"]!.GetValue<bool>());
        var member = body["member"]!.AsObject();
        Assert.Equal("invited", member["status"]!.GetValue<string>());
        Assert.Equal("staff", member["role"]!.GetValue<string>());
        Assert.Equal(username, member["username"]!.GetValue<string>());
        Assert.Equal("linked", member["appAccount"]!.GetValue<string>());
        var id = member["staffId"]!.GetValue<Guid>();
        Assert.Equal([(1, manager.Id, "Joins the review team")],
            (await ActionsAsync(id)).Select(action => ((int)action.Kind, action.By!.Value, action.Reason!)));

        // The emailed link leads to a working account. The answer itself never shows the secret.
        Assert.DoesNotContain(LinkToken(api, email), body.ToJsonString(), StringComparison.Ordinal);
        using var browser = Browser(api);
        var secret = await SetUpAsync(api, browser, LinkToken(api, email));
        await SignInAgainAsync(api, browser, email, secret);
        using var refused = await GetAsync(browser, Members);
        await AssertProblemAsync(refused, HttpStatusCode.Forbidden, "forbidden");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertManagerOnlyAsync(api, client => PostAsync(client, Members, Invitation(NewStaffAddress())));

        using var manager = await ManagerAsync(api);
        foreach (var (field, value) in new (string, string?)[]
        {
            ("email", "nobody"), ("name", " "), ("name", new string('a', 81)), ("name", "Two\nlines"),
            ("role", "owner"), ("reason", ""), ("reason", new string('a', 501)), ("username", "no such person"),
            ("username", "nobody_" + Guid.NewGuid().ToString("N")[..12]), ("username", null)
        })
        {
            var body = Invitation(NewStaffAddress());
            body[field] = value;
            body["hasNoAccount"] = field != "username";
            using var refused = await PostAsync(manager.Client, Members, body);
            var problem = await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
            Assert.Equal(field, problem["field"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task SomebodyWithoutAnAccountIsMarkedAndNeverBothAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        using (var response = await PostAsync(manager.Client, Members, Invitation(NewStaffAddress())))
        {
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var member = (await RegistrationApi.ReadObjectAsync(response))["member"]!;
            Assert.Equal("none", member["appAccount"]!.GetValue<string>());
            Assert.Null(member["username"]);
        }

        // An account that was added before the question existed has no answer.
        var (old, _, _) = await InvitedAsync(api, StaffRole.Staff);
        using (var list = await GetAsync(manager.Client, Members))
        {
            var known = (await RegistrationApi.ReadObjectAsync(list))["items"]!.AsArray()
                .Single(item => item!["staffId"]!.GetValue<Guid>() == old);
            Assert.Equal("unknown", known!["appAccount"]!.GetValue<string>());
        }

        var body = Invitation(NewStaffAddress(), username: "sita.rai");
        body["hasNoAccount"] = true;
        using var both = await PostAsync(manager.Client, Members, body);
        var problem = await AssertProblemAsync(both, HttpStatusCode.BadRequest, "invalid_input");
        Assert.Equal("hasNoAccount", problem["field"]!.GetValue<string>());
    }

    [Fact]
    public async Task OneOpenAccountPerAddressAndPersonAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        var (_, userId) = await api.RegisterAsync();
        var username = await api.Registration.ScalarAsync<string>("SELECT username FROM wecan.users WHERE id = $1", userId);
        var email = NewStaffAddress();
        var first = await InviteAsync(email, username);
        foreach (var (sameEmail, sameUser) in new[] { (email.ToUpperInvariant(), (string?)null), (NewStaffAddress(), username) })
        {
            using var taken = await PostAsync(manager.Client, Members, Invitation(sameEmail, username: sameUser));
            await AssertProblemAsync(taken, HttpStatusCode.Conflict, "already_staff");
        }

        // Somebody who left and returns gets a new account, with another role if the manager chooses.
        using (var closed = await PostAsync(manager.Client, $"{Members}/{first}/closure", Reason("Left")))
        {
            Assert.Equal(HttpStatusCode.NoContent, closed.StatusCode);
        }

        Assert.NotEqual(first, await InviteAsync(email, username));

        async Task<Guid> InviteAsync(string address, string? name)
        {
            using var response = await PostAsync(manager.Client, Members, Invitation(address, username: name));
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await RegistrationApi.ReadObjectAsync(response))["member"]!["staffId"]!.GetValue<Guid>();
        }
    }

    [Fact]
    public async Task AFailedEmailIsReportedAndTheAccountStaysAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        api.Registration.Sender.Available = false;
        using var response = await PostAsync(manager.Client, Members, Invitation(NewStaffAddress()));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.False((await RegistrationApi.ReadObjectAsync(response))["emailSent"]!.GetValue<bool>());
    }
}
