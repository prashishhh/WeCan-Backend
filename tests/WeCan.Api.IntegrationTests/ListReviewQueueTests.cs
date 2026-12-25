using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListReviewQueue: urgent first, one item per record, and nothing about the caller, their friends or the team.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListReviewQueueTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await EmptyQueueAsync();
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.HiddenAsync();
        using var chandra = await people.VisibleAsync();
        using var dipa = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);

        var calm = await ReportedAsync(asha.Client, chandra.Id, "scam");
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        var urgent = await ReportedAsync(asha.Client, dipa.Id, "unsafe_activity");
        // A second report about the same record joins the case.
        Assert.Equal(calm, await ReportedAsync(bikash.Client, chandra.Id, "impersonation"));

        using (var response = await GetAsync(staff.Client, Queue))
        {
            var list = await OkAsync(response);
            Assert.Equal(2, list["waiting"]!.GetValue<int>());
            Assert.Equal(0, list["forOthers"]!.GetValue<int>());
            var items = list["items"]!.AsArray();
            Assert.Equal([urgent, calm], items.Select(item => item!["itemId"]!.GetValue<Guid>()));
            var first = items[0]!;
            Assert.Equal("report_case", first["type"]!.GetValue<string>());
            Assert.Equal("profile", first["targetType"]!.GetValue<string>());
            Assert.Equal(dipa.Id, first["userId"]!.GetValue<Guid>());
            Assert.True(first["urgent"]!.GetValue<bool>());
            Assert.False(first["critical"]!.GetValue<bool>());
            Assert.Equal(TimeSpan.FromHours(1), first["dueAt"]!.GetValue<DateTimeOffset>()
                - first["waitingSince"]!.GetValue<DateTimeOffset>());
            Assert.Equal(TimeSpan.FromHours(24), items[1]!["dueAt"]!.GetValue<DateTimeOffset>()
                - items[1]!["waitingSince"]!.GetValue<DateTimeOffset>());
        }

        // A later urgent report moves the whole case up.
        using var esha = await people.HiddenAsync();
        await ReportedAsync(esha.Client, chandra.Id, "threat");
        using var again = await GetAsync(staff.Client, Queue);
        Assert.Equal(calm, (await OkAsync(again))["items"]![0]!["itemId"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await EmptyQueueAsync();
        await using var people = new ConnectionsApi();
        await AssertStaffOnlyAsync(people.Api, client => GetAsync(client, Queue));

        using var reporter = await people.HiddenAsync();
        using var own = await people.VisibleAsync();
        using var friend = await people.VisibleAsync();
        using var manager = await people.VisibleAsync();
        await ConnectAsync(own, friend);
        using var staff = await StaffAsync(people.Api);
        using var boss = await ManagerAsync(people.Api);
        await LinkAsync(staff, own.Id);
        await LinkAsync(boss, manager.Id);
        foreach (var person in new[] { own, friend, manager })
        {
            await ReportedAsync(reporter.Client, person.Id);
        }

        // Staff only learn that others have work. The manager takes all but the case about themselves.
        Assert.Equal((0, 3), await CountsAsync(staff.Client));
        Assert.Equal((2, 1), await CountsAsync(boss.Client));
    }

    private static async Task<(int Waiting, int ForOthers)> CountsAsync(HttpClient client)
    {
        using var response = await GetAsync(client, Queue);
        var list = await OkAsync(response);
        Assert.Equal(list["waiting"]!.GetValue<int>(), list["items"]!.AsArray().Count);
        return (list["waiting"]!.GetValue<int>(), list["forOthers"]!.GetValue<int>());
    }
}
