using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.PlacesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RemovePlaceCover: the photo and its credit are gone at once, and the files soon after.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemovePlaceCoverTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        var id = await IdAsync(1);
        using var asha = await api.People.HiddenAsync();
        using var staff = await StaffAsync(api.People.Api);
        await DoneAsync(SetCoverAsync(staff.Client, id, OpenLicence()));
        await DoneAsync(RemoveCoverAsync(staff.Client, id));
        Assert.Equal($"36 {staff.Id} f", await LastDecisionAsync(id));
        var place = await OpenedAsync(asha.Client, id);
        Assert.Null(place["card"]!["cover"]);
        Assert.Null(place["coverCredit"]);
        Assert.Null((await StaffOpenedAsync(staff.Client, id))["cover"]);
        await ModerationApi.CleanUpAsync(api.People.Api, "photos");
        Assert.Empty(api.People.Api.Photos.Files);

        // Repeating it changes nothing and records nothing.
        await DoneAsync(RemoveCoverAsync(staff.Client, id));
        Assert.Equal(1, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.staff_actions WHERE record_id = $1 AND kind = 36", id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        var id = await IdAsync(1);
        await AssertStaffOnlyAsync(api.People.Api, client => RemoveCoverAsync(client, id));
        using var staff = await StaffAsync(api.People.Api);
        await RefusedAsync(RemoveCoverAsync(staff.Client, Guid.NewGuid()), HttpStatusCode.NotFound, "not_found");
    }
}
