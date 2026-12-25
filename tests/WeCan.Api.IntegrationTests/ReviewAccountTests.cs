using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ReviewAccount: the public profile, the restriction and the history, without a contact.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ReviewAccountTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var caseId = await ReportedAsync(asha.Client, bikash.Id);
        var account = await ReadAsync(staff.Client, bikash.Id);
        Assert.Equal("active", account["person"]!["status"]!.GetValue<string>());
        Assert.Equal(Bio, account["bio"]!.GetValue<string>());
        Assert.True(account["visible"]!.GetValue<bool>());
        Assert.Null(account["restriction"]);
        Assert.Empty(account["actions"]!.AsArray());
        Assert.Null(account["cases"]![0]!["outcome"]);
        Assert.DoesNotContain(bikash.Email, account.ToJsonString(), StringComparison.OrdinalIgnoreCase);

        await DecidedAsync(staff.Client, Account(bikash.Id, "/suspension"), Suspension(3, "scam", caseId));
        account = await ReadAsync(staff.Client, bikash.Id);
        Assert.Equal("suspended", account["person"]!["status"]!.GetValue<string>());
        Assert.False(account["visible"]!.GetValue<bool>());
        var restriction = account["restriction"]!;
        Assert.Equal("suspension", restriction["type"]!.GetValue<string>());
        Assert.Equal("scam", restriction["rule"]!.GetValue<string>());
        Assert.Equal(TimeSpan.FromDays(3), restriction["endsAt"]!.GetValue<DateTimeOffset>()
            - restriction["startedAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal("account_action", account["cases"]![0]!["outcome"]!.GetValue<string>());
        var action = Assert.Single(account["actions"]!.AsArray())!;
        Assert.Equal("account_suspended", action["action"]!.GetValue<string>());
        Assert.Equal("Test Member", action["staffName"]!.GetValue<string>());
        Assert.Equal(Why, action["reason"]!.GetValue<string>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.VisibleAsync();
        using var friend = await people.VisibleAsync();
        await ConnectAsync(bikash, friend);
        await AssertStaffOnlyAsync(people.Api, client => GetAsync(client, Account(bikash.Id)));

        using var staff = await StaffAsync(people.Api);
        using (var missing = await GetAsync(staff.Client, Account(Guid.NewGuid())))
        {
            await AssertProblemAsync(missing, HttpStatusCode.NotFound, "not_found");
        }

        await LinkAsync(staff, bikash.Id);
        foreach (var person in new[] { bikash, friend })
        {
            using var refused = await GetAsync(staff.Client, Account(person.Id));
            await AssertProblemAsync(refused, HttpStatusCode.Forbidden, "conflict_of_interest");
        }
    }

    private static async Task<JsonObject> ReadAsync(HttpClient client, Guid userId)
    {
        using var response = await GetAsync(client, Account(userId));
        return await OkAsync(response);
    }
}
