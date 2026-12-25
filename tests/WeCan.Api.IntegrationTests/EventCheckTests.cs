using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.EventsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>The first event of an organizer in the hands of staff.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class EventCheckTests
{
    [Fact]
    public async Task StaffReadItAsItWasSentAndApproveItAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        await ModerationApi.EmptyQueueAsync();
        using var staff = await StaffApi.StaffAsync(people.Api);
        var id = await DraftedAsync(people, asha.Client);
        await PublishAsync(asha.Client, id);
        var item = Assert.Single(await ItemsAsync(DiscoveryProfileApi.GetAsync(staff.Client, ModerationApi.Queue)))!;
        Assert.Equal("content_check", item["type"]!.GetValue<string>());
        Assert.Equal("event", item["targetType"]!.GetValue<string>());
        var route = $"{CommunitiesApi.Checks}/{item["itemId"]!.GetValue<Guid>()}";
        using var response = await DiscoveryProfileApi.GetAsync(staff.Client, route);
        var opened = await AccountNamesApi.OkAsync(response);
        Assert.Equal((id, asha.Id),
            (opened["targetId"]!.GetValue<Guid>(), opened["owner"]!["userId"]!.GetValue<Guid>()));
        var content = opened["content"]!;
        Assert.Equal(("Lake clean-up", "The boat house", Link), (content["title"]!.GetValue<string>(),
            content["venue"]!.GetValue<string>(), content["onlineLink"]!.GetValue<string>()));
        Assert.Equal(("public", "Asia/Kathmandu"),
            (content["visibility"]!.GetValue<string>(), content["timeZone"]!.GetValue<string>()));
        Assert.Equal(10, content["capacity"]!.GetValue<int>());
        Assert.Equal((await OpenedAsync(asha.Client, id))["card"]!["startsAt"]!.GetValue<DateTimeOffset>(),
            content["startsAt"]!.GetValue<DateTimeOffset>());
        Assert.Null(content["rules"]);

        await ModerationApi.DecidedAsync(staff.Client, route + "/approval", []);
        Assert.Equal("published", await CardAsync(asha.Client, id, "status"));
        Assert.Equal(["event_approved"], await ToldAsync(people, asha.Client, id));
    }

    [Fact]
    public async Task ARefusalTellsTheOrganizerWhyAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        using var staff = await StaffApi.StaffAsync(people.Api);
        var id = await DraftedAsync(people, asha.Client);
        await PublishAsync(asha.Client, id);
        await ModerationApi.DecidedAsync(staff.Client, $"{CommunitiesApi.Checks}/{await CheckOfAsync(id)}/refusal",
            new JsonObject { ["message"] = "Say what people should bring." });
        Assert.Equal("Say what people should bring.",
            (await OpenedAsync(asha.Client, id))["refusal"]!.GetValue<string>());
        Assert.Equal(["event_refused"], await ToldAsync(people, asha.Client, id));
    }

    [Fact]
    public async Task OneDecisionWinsAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        using var staff = await StaffApi.StaffAsync(people.Api);
        var id = await DraftedAsync(people, asha.Client);
        await PublishAsync(asha.Client, id);
        var check = $"{CommunitiesApi.Checks}/{await CheckOfAsync(id)}";
        var answers = await Task.WhenAll(StaffApi.PostAsync(staff.Client, check + "/approval", []),
            StaffApi.PostAsync(staff.Client, check + "/refusal", new JsonObject { ["message"] = "Not this one" }),
            ActAsync(asha.Client, id, "cancel"));
        Assert.Equal(HttpStatusCode.NoContent, answers[2].StatusCode);
        Assert.InRange(answers.Take(2).Count(answer => answer.StatusCode == HttpStatusCode.NoContent), 0, 1);
        Array.ForEach(answers, answer => answer.Dispose());
        Assert.Equal("cancelled", await CardAsync(asha.Client, id, "status"));
    }
}
