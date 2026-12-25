using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>FindAccount: a whole username, address or number finds one account, and no contact is ever shown.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class FindAccountTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        var (phone, phoneId) = await people.Api.RegisterByPhoneAsync();
        using var staff = await StaffAsync(people.Api);
        var username = await CurrentUsernameAsync(people.Api.Registration, bikash.Id);
        foreach (var query in new[] { username, "@" + username.ToUpperInvariant(), $" {bikash.Email} " })
        {
            var account = (await SearchAsync(staff.Client, query))!;
            Assert.Equal(bikash.Id, account["person"]!["userId"]!.GetValue<Guid>());
            Assert.True(account["canHandle"]!.GetValue<bool>());
            Assert.DoesNotContain(bikash.Email, account.ToJsonString(), StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(phoneId, (await SearchAsync(staff.Client, phone))!["person"]!["userId"]!.GetValue<Guid>());
        Assert.Null(await SearchAsync(staff.Client, username[..^1]));
        Assert.Null(await SearchAsync(staff.Client, "nobody@example.com"));

        await LinkAsync(staff, bikash.Id);
        Assert.False((await SearchAsync(staff.Client, username))!["canHandle"]!.GetValue<bool>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var body = new JsonObject { ["query"] = "somebody" };
        await AssertStaffOnlyAsync(api, client => PostAsync(client, Accounts + "/search", body));
        using var staff = await StaffAsync(api);
        foreach (var query in new[] { "", "  ", "two words", "+12", "+977 98x", new string('a', 255) })
        {
            await RefusedAsync(staff.Client, Accounts + "/search", new JsonObject { ["query"] = query },
                HttpStatusCode.BadRequest, "invalid_input", "query");
        }
    }

    private static async Task<JsonNode?> SearchAsync(HttpClient client, string query)
    {
        using var response = await PostAsync(client, Accounts + "/search", new JsonObject { ["query"] = query });
        return (await OkAsync(response))["account"];
    }
}
