using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.PlacesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CorrectPlace: a correction stays when the source is read again, and answers the reports.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CorrectPlaceTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await EmptyQueueAsync();
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        var id = await IdAsync(1);
        using var asha = await api.People.HiddenAsync();
        using var staff = await StaffAsync(api.People.Api);
        var report = await ReportedAsync(asha.Client, id, "incorrect_place_data", "place", "It moved to Pokhara");
        Assert.Equal([id], await WaitingAsync(staff.Client));

        var moved = Content("Himalayan Java Lakeside");
        (moved["latitude"], moved["longitude"], moved["openingHours"]) = (28.2096m, 83.9560m, null);
        await DoneAsync(PlacesApi.CorrectAsync(staff.Client, id, Correction(moved, reportCount: 1)));
        Assert.Empty(await WaitingAsync(staff.Client));
        Assert.Equal("closed 4 0", await CaseStateAsync(report));
        Assert.Equal($"21 {staff.Id} t", await PlacesApi.LastDecisionAsync(id));
        await ShowsAsync(asha.Client, "Himalayan Java Lakeside", "np-kaski-pokhara", hours: null);
        // What stayed the same is no correction.
        Assert.Equal(["area", "latitude", "longitude", "name", "openingHours"], await CorrectedAsync());

        // The source changes a field that nobody corrected, then one that the team did.
        await api.RefreshAsync(staff, Cafe(1) with { Address = "Lakeside" });
        Assert.Empty(await WaitingAsync(staff.Client));
        await api.RefreshAsync(staff, Cafe(1, "Java Coffee") with { Address = "Lakeside" });
        Assert.Equal([id], await WaitingAsync(staff.Client));
        using var later = await api.People.AgainAsync(asha);
        var shown = await ShowsAsync(later.Client, "Himalayan Java Lakeside", "np-kaski-pokhara", hours: null);
        Assert.Equal("Lakeside", shown["card"]!["address"]!.GetValue<string>());
        var name = (await StaffOpenedAsync(staff.Client, id))["corrections"]!.AsArray()
            .Single(item => item!["field"]!.GetValue<string>() == "name")!;
        Assert.Equal(("Himalayan Java Lakeside", "Java Coffee", "Himalayan Java", true),
            (name["shown"]!.GetValue<string>(), name["source"]!.GetValue<string>(),
                name["sourceBefore"]!.GetValue<string>(), name["isNew"]!.GetValue<bool>()));

        // Sending what the source says takes the correction back.
        var original = Content("Java Coffee");
        original["address"] = "Lakeside";
        await DoneAsync(PlacesApi.CorrectAsync(staff.Client, id, Correction(original)));
        Assert.Empty(await CorrectedAsync());
        Assert.Empty(await WaitingAsync(staff.Client));
        await ShowsAsync(later.Client, "Java Coffee", "np-kathmandu-kathmandu", "Mo-Su 07:00-21:00");

        async Task<JsonObject> ShowsAsync(HttpClient client, string wanted, string area, string? hours)
        {
            var place = await OpenedAsync(client, id);
            Assert.Equal(wanted, place["card"]!["name"]!.GetValue<string>());
            Assert.Equal(area, place["card"]!["area"]!["code"]!.GetValue<string>());
            Assert.Equal(hours, place["openingHours"]?.GetValue<string>());
            return place;
        }

        async Task<string[]> CorrectedAsync() => [.. (await StaffOpenedAsync(staff.Client, id))["corrections"]!.AsArray()
            .Select(item => item!["field"]!.GetValue<string>())];
    }

    [Fact]
    public async Task ACorrectionThatTheSourceTakesOverIsDoneAsync()
    {
        await EmptyQueueAsync();
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        var id = await IdAsync(1);
        using var staff = await StaffAsync(api.People.Api);
        await DoneAsync(PlacesApi.CorrectAsync(staff.Client, id, Correction(Content("Java Coffee"))));
        await api.RefreshAsync(staff, Cafe(1, "Java Coffee"));
        Assert.Empty((await StaffOpenedAsync(staff.Client, id))["corrections"]!.AsArray());
        Assert.Empty(await WaitingAsync(staff.Client));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await EmptyQueueAsync();
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        var id = await IdAsync(1);
        await AssertStaffOnlyAsync(api.People.Api,
            client => PlacesApi.CorrectAsync(client, id, Correction(Content())));
        using var asha = await api.People.HiddenAsync();
        using var staff = await StaffAsync(api.People.Api);
        await RefusedAsync(PlacesApi.CorrectAsync(staff.Client, Guid.NewGuid(), Correction(Content())),
            HttpStatusCode.NotFound, "not_found");
        await RefusedAsync(PlacesApi.CorrectAsync(staff.Client, id, Correction(Content(), reportCount: -1)),
            HttpStatusCode.BadRequest, "invalid_input");
        var outside = Content();
        (outside["latitude"], outside["longitude"]) = (28.6139m, 77.2090m);
        await RefusedAsync(PlacesApi.CorrectAsync(staff.Client, id, Correction(outside)),
            HttpStatusCode.BadRequest, "invalid_input");

        // A report that the screen does not show yet is not answered unseen.
        var report = await ReportedAsync(asha.Client, id, "scam", "place");
        await RefusedAsync(PlacesApi.CorrectAsync(staff.Client, id, Correction(Content("New name"))),
            HttpStatusCode.Conflict, "case_changed");
        Assert.Equal("open 0 1", await CaseStateAsync(report));
        Assert.Equal(["Himalayan Java"], await NamesAsync(asha.Client));
    }
}
