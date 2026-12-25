using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListStaffActions: a manager reads who did what and why, page by page.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListStaffActionsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        using var manager = await ManagerAsync(people.Api);
        await DecidedAsync(staff.Client, Account(bikash.Id, "/warnings"), Decision("scam"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await DecidedAsync(staff.Client, Account(bikash.Id, "/suspension"), Suspension());

        var first = await PageAsync(manager.Client, $"?staffId={staff.Id}&limit=1");
        var item = Assert.Single(first["items"]!.AsArray())!;
        Assert.Equal("account_suspended", item["action"]!.GetValue<string>());
        Assert.Equal(bikash.Id, item["userId"]!.GetValue<Guid>());
        Assert.Equal("Test Member", item["staffName"]!.GetValue<string>());
        Assert.Equal(Why, item["reason"]!.GetValue<string>());
        Assert.NotNull(item["endsAt"]);

        // The rest: the warning, the sign-in and the setup of the account.
        var rest = await PageAsync(manager.Client, $"?staffId={staff.Id}&cursor={first["nextCursor"]}");
        Assert.Equal(["account_warned", "staff_signed_in", "staff_set_up"],
            rest["items"]!.AsArray().Select(other => other!["action"]!.GetValue<string>()));
        Assert.Null(rest["nextCursor"]);

        // Decisions about the manager's own account stay hidden from them.
        await LinkAsync(manager, bikash.Id);
        Assert.Equal(2, (await PageAsync(manager.Client, $"?staffId={staff.Id}"))["items"]!.AsArray().Count);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertManagerOnlyAsync(api, client => GetAsync(client, Actions), sensitive: false);
        using var manager = await ManagerAsync(api);
        foreach (var query in new[] { "?limit=0", "?limit=51", "?cursor=nonsense" })
        {
            using var refused = await GetAsync(manager.Client, Actions + query);
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
        }
    }

    private static async Task<JsonObject> PageAsync(HttpClient client, string query)
    {
        using var response = await GetAsync(client, Actions + query);
        return await OkAsync(response);
    }
}
