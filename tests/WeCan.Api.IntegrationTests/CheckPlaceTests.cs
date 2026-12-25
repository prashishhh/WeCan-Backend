using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.PlacesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CheckPlace: a place is right as it is, so its reports and news of the source are answered.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CheckPlaceTests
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
        var report = await ReportedAsync(asha.Client, id, "incorrect_place_data", "place", "Closed on Saturday");
        var place = await StaffOpenedAsync(staff.Client, id);
        Assert.Equal(1, place["reportCount"]!.GetValue<int>());
        Assert.Equal("Closed on Saturday", place["reports"]![0]!["note"]!.GetValue<string>());
        await DoneAsync(CheckAsync(staff.Client, id, reportCount: 1));
        Assert.Equal("closed 1 0", await CaseStateAsync(report));
        Assert.Equal($"24 {staff.Id} t", await PlacesApi.LastDecisionAsync(id));

        // The team stays with its correction, until the source says something else again.
        await DoneAsync(CorrectAsync(staff.Client, id, Correction(Content("Java House"))));
        await api.RefreshAsync(staff, Cafe(1, "Java Coffee"));
        Assert.Equal([id], await WaitingAsync(staff.Client));
        await DoneAsync(CheckAsync(staff.Client, id));
        Assert.Empty(await WaitingAsync(staff.Client));
        await api.RefreshAsync(staff, Cafe(1, "Java Coffee"));
        Assert.Empty(await WaitingAsync(staff.Client));
        await api.RefreshAsync(staff, Cafe(1, "Java Bar"));
        Assert.Equal([id], await WaitingAsync(staff.Client));
        using var later = await api.People.AgainAsync(asha);
        Assert.Equal(["Java House"], await NamesAsync(later.Client));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await EmptyQueueAsync();
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1), Cafe(2), Cafe(3), Cafe(4));
        var id = await IdAsync(1);
        await AssertStaffOnlyAsync(api.People.Api, client => CheckAsync(client, id));
        using var asha = await api.People.HiddenAsync();
        using var staff = await StaffAsync(api.People.Api);
        await RefusedAsync(CheckAsync(staff.Client, Guid.NewGuid()), HttpStatusCode.NotFound, "not_found");
        await RefusedAsync(CheckAsync(staff.Client, id, reportCount: -1), HttpStatusCode.BadRequest, "invalid_input");
        await ReportedAsync(asha.Client, id, "scam", "place");
        await RefusedAsync(CheckAsync(staff.Client, id), HttpStatusCode.Conflict, "case_changed");

        // Whether a lost place still exists is a yes or a no.
        await api.RefreshAsync(staff, Cafe(2), Cafe(3), Cafe(4));
        await RefusedAsync(CheckAsync(staff.Client, id, reportCount: 1), HttpStatusCode.Conflict,
            "place_needs_decision");
    }
}
