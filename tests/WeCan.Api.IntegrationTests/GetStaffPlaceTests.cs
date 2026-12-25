using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.PlacesApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetStaffPlace: what people see, what the source says and what was reported.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetStaffPlaceTests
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
        await ReportedAsync(asha.Client, id, "incorrect_place_data", "place", "Wrong hours");

        var place = await StaffOpenedAsync(staff.Client, id);
        Assert.Equal(("Himalayan Java", "openstreetmap", "listed"), (place["card"]!["name"]!.GetValue<string>(),
            place["card"]!["source"]!.GetValue<string>(), place["card"]!["status"]!.GetValue<string>()));
        Assert.Equal("https://www.openstreetmap.org/node/1", place["sourceUrl"]!.GetValue<string>());
        Assert.Null(place["checkedAt"]);
        Assert.Null(place["missingSince"]);
        Assert.Empty(place["corrections"]!.AsArray());
        var report = Assert.Single(place["reports"]!.AsArray())!.AsObject();
        // Who sent it stays out.
        Assert.Equal(["reason", "note", "reportedAt"], report.Select(member => member.Key));
        Assert.DoesNotContain(asha.Id.ToString(), place.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = await StartAsync();
        await AssertStaffOnlyAsync(api.People.Api, client => StaffGetAsync(client, $"/{Guid.NewGuid()}"));
        using var staff = await StaffAsync(api.People.Api);
        await ConnectionsApi.RefusedAsync(StaffGetAsync(staff.Client, $"/{Guid.NewGuid()}"), HttpStatusCode.NotFound,
            "not_found");
    }
}
