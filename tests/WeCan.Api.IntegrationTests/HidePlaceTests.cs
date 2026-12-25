using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.PlacesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>HidePlace: gone for everybody, also after the source is read again.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class HidePlaceTests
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
        var report = await ReportedAsync(asha.Client, id, "unsafe_activity", "place");
        await DoneAsync(HideAsync(staff.Client, id, reportCount: 1));
        Assert.Equal("closed 4 0", await CaseStateAsync(report));
        Assert.Equal($"23 {staff.Id} t {Why}", await PlacesApi.LastDecisionAsync(id));
        Assert.Empty(await NamesAsync(asha.Client));
        await RefusedAsync(PlacesApi.GetAsync(asha.Client, id), HttpStatusCode.NotFound, "not_found");

        await DoneAsync(HideAsync(staff.Client, id));
        await api.RefreshAsync(staff, Cafe(1, "Another name"));
        using var later = await api.People.AgainAsync(asha);
        Assert.Empty(await NamesAsync(later.Client));
        Assert.Empty(await WaitingAsync(staff.Client));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await EmptyQueueAsync();
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        var id = await IdAsync(1);
        await AssertStaffOnlyAsync(api.People.Api, client => HideAsync(client, id));
        using var asha = await api.People.HiddenAsync();
        using var staff = await StaffAsync(api.People.Api);
        await RefusedAsync(HideAsync(staff.Client, Guid.NewGuid()), HttpStatusCode.NotFound, "not_found");
        await RefusedAsync(HideAsync(staff.Client, id, reason: " "), HttpStatusCode.BadRequest, "invalid_input");
        await ReportedAsync(asha.Client, id, "scam", "place");
        await RefusedAsync(HideAsync(staff.Client, id), HttpStatusCode.Conflict, "case_changed");
        Assert.Single(await NamesAsync(asha.Client));
    }
}
