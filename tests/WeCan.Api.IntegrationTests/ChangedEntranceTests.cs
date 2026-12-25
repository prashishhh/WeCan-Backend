using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// UpdateEvent: nobody is sent to another entrance before staff agree, however few letters differ. The first test comes from
/// the independent review of Module 2.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ChangedEntranceTests
{
    [Theory]
    [InlineData("Community Hall North Gate", "Community Hall South Gate")]
    [InlineData("Park West Entrance", "Park East Entrance")]
    public async Task ChangingTheMeetingPointNeedsReviewAsync(string original, string proposed)
    {
        await using var people = EventsApi.People();
        using var host = await people.VisibleAsync();
        using var guest = await people.VisibleAsync();
        var id = await PublishedAsync(people, host.Client, ("venue", original));
        await DoneAsync(RegisterAsync(guest.Client, id));
        var waits = await ChangedAsync(host.Client, id, Plan(people, ("venue", proposed)));
        var shown = (await OpenedAsync(guest.Client, id))["venue"]!.GetValue<string>();
        Assert.Equal((true, original), (waits, shown));
    }

    [Theory]
    [InlineData("Community Hall North Gate", "Community Hall South Gate")]
    [InlineData("सामुदायिक भवन, पूर्वी ढोका", "सामुदायिक भवन, पश्चिमी ढोका")]
    public async Task AnApprovedEntranceReachesTheGuestsAsync(string original, string proposed)
    {
        await using var people = EventsApi.People();
        using var staff = await StaffApi.StaffAsync(people.Api);
        using var host = await people.VisibleAsync();
        using var guest = await people.VisibleAsync();
        var id = await WaitingAsync(people, host, guest, original, proposed);

        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(5));
        var decidedAt = people.Api.Registration.Clock.GetUtcNow();
        await ModerationApi.DecidedAsync(staff.Client, $"{CommunitiesApi.Checks}/{await CheckOfAsync(id)}/approval", []);

        Assert.Equal(proposed, await VenueAsync(guest.Client, id));
        Assert.Equal(["event_changed", "event_registered"], await ToldAsync(people, guest.Client, id));
        var news = (await ItemsAsync(NotificationsAsync(guest.Client)))
            .Single(item => item!["type"]!.GetValue<string>() == "event_changed")!;
        Assert.InRange(news["createdAt"]!.GetValue<DateTimeOffset>(), decidedAt, DateTimeOffset.MaxValue);
        Assert.Contains("event_change_approved", await ToldAsync(people, host.Client, id));
        Assert.Null((await OpenedAsync(host.Client, id))["change"]);
        // Whoever cannot find the new entrance can still give the seat back.
        await DoneAsync(UnregisterAsync(guest.Client, id));
    }

    [Theory]
    [InlineData("Park West Entrance", "Park East Entrance")]
    [InlineData("पोखरा सभागृह, उत्तरी गेट", "पोखरा सभागृह, दक्षिणी गेट")]
    public async Task ARefusedEntranceNeverReachesTheGuestsAsync(string original, string proposed)
    {
        await using var people = EventsApi.People();
        using var staff = await StaffApi.StaffAsync(people.Api);
        using var host = await people.VisibleAsync();
        using var guest = await people.VisibleAsync();
        var id = await WaitingAsync(people, host, guest, original, proposed);

        await ModerationApi.DecidedAsync(staff.Client, $"{CommunitiesApi.Checks}/{await CheckOfAsync(id)}/refusal",
            new JsonObject { ["message"] = "That gate is closed." });

        Assert.Equal(original, await VenueAsync(guest.Client, id));
        Assert.Equal(["event_registered"], await ToldAsync(people, guest.Client, id));
        Assert.Contains("event_change_refused", await ToldAsync(people, host.Client, id));
        var mine = await OpenedAsync(host.Client, id);
        Assert.Equal((original, "That gate is closed."),
            (mine["venue"]!.GetValue<string>(), mine["refusal"]!.GetValue<string>()));
        // The refused entrance does not become the one that later corrections are compared with.
        Assert.True(await ChangedAsync(host.Client, id, Plan(people, ("venue", proposed.ToUpperInvariant()))));
        Assert.False(await ChangedAsync(host.Client, id, Plan(people, ("venue", $"{original}."))));
        Assert.Equal($"{original}.", await VenueAsync(guest.Client, id));
    }

    // A published event with a registered guest, who neither sees nor hears of the entrance that waits for staff.
    private static async Task<Guid> WaitingAsync(ConnectionsApi people, Member host, Member guest, string original,
        string proposed)
    {
        var id = await PublishedAsync(people, host.Client, ("venue", original));
        await DoneAsync(RegisterAsync(guest.Client, id));
        Assert.True(await ChangedAsync(host.Client, id, Plan(people, ("venue", proposed))));
        Assert.Equal(original, await VenueAsync(guest.Client, id));
        Assert.Equal(["event_registered"], await ToldAsync(people, guest.Client, id));
        Assert.Equal(proposed, (await OpenedAsync(host.Client, id))["change"]!["venue"]!.GetValue<string>());
        return id;
    }

    private static async Task<string> VenueAsync(HttpClient client, Guid id) =>
        (await OpenedAsync(client, id))["venue"]!.GetValue<string>();
}
