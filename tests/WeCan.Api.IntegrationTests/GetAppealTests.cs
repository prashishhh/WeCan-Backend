using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.AccountPageApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetAppeal: staff read an appeal from the waiting list, with what they need to decide.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetAppealTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await EmptyQueueAsync();
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        using var other = await StaffAsync(people.Api);
        await SuspendedAsync(staff, bikash.Id);
        using var browser = people.Api.Browser();
        var sentAt = people.Api.Registration.Clock.GetUtcNow();
        var id = await AppealedAsync(browser, bikash.Email);

        using (var queue = await GetAsync(other.Client, Queue))
        {
            var item = Assert.Single((await OkAsync(queue))["items"]!.AsArray())!;
            Assert.Equal("appeal", item["type"]!.GetValue<string>());
            Assert.Equal(id, item["itemId"]!.GetValue<Guid>());
        }

        using var response = await GetAsync(other.Client, Appeals(id));
        var appeal = await OkAsync(response);
        Assert.Equal(bikash.Id, appeal["person"]!["userId"]!.GetValue<Guid>());
        Assert.Equal("It was not me.", appeal["text"]!.GetValue<string>());
        Assert.Equal("suspension", appeal["restriction"]!["type"]!.GetValue<string>());
        Assert.Equal("harassment", appeal["restriction"]!["rule"]!.GetValue<string>());
        Assert.Equal(sentAt.AddHours(24), appeal["dueAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal("Test Member", appeal["decidedBy"]!.GetValue<string>());
        Assert.Equal(Why, appeal["reason"]!.GetValue<string>());
        Assert.False(appeal["wasOwnDecision"]!.GetValue<bool>());

        using var own = await GetAsync(staff.Client, Appeals(id));
        Assert.True((await OkAsync(own))["wasOwnDecision"]!.GetValue<bool>());
        // Reading somebody's appeal is on record.
        Assert.Equal(2, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.staff_actions WHERE subject_user_id = $1 AND kind = 26", bikash.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        await SuspendedAsync(staff, bikash.Id);
        using var browser = people.Api.Browser();
        var id = await AppealedAsync(browser, bikash.Email);
        await AssertStaffOnlyAsync(people.Api, client => GetAsync(client, Appeals(id)));
        await MissingAsync(staff, Guid.NewGuid());

        // The person's own account, on the team by now, cannot look into the case.
        await LinkAsync(staff, bikash.Id);
        await MissingAsync(staff, id);
        await OwnerAsync("UPDATE wecan.staff_accounts SET app_user_id = NULL WHERE id = $1", staff.Id);

        // A lifted suspension answers the appeal.
        await DecidedAsync(staff.Client, Account(bikash.Id, "/restriction-lift"), Reason("A mistake"));
        await MissingAsync(staff, id);
    }

    private static async Task MissingAsync(Person staff, Guid id)
    {
        using var response = await GetAsync(staff.Client, Appeals(id));
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "not_found");
    }
}
