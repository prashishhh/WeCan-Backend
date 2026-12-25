using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.PlacesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListPlace: a lost, hidden or draft place is shown again.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListPlaceTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await EmptyQueueAsync();
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1, "Attic"), Cafe(2, "Beans"), Cafe(3, "Corner"), Cafe(4, "Deck"));
        var (saved, other) = (await IdAsync(1), await IdAsync(2));
        using var asha = await api.People.HiddenAsync();
        await DoneAsync(SavedItemsApi.SaveAsync(asha.Client, "place", saved));
        using var staff = await StaffAsync(api.People.Api);
        await api.RefreshAsync(staff, Cafe(2, "Beans"), Cafe(3, "Corner"), Cafe(4, "Deck"));

        // Staff look at a lost place when somebody saved it.
        Assert.Equal([saved], await WaitingAsync(staff.Client));
        Assert.NotNull((await StaffOpenedAsync(staff.Client, saved))["missingSince"]);
        await DoneAsync(ListForAllAsync(staff.Client, saved));
        Assert.Empty(await WaitingAsync(staff.Client));
        Assert.Equal($"22 {staff.Id} f", await PlacesApi.LastDecisionAsync(saved));
        await DoneAsync(HideAsync(staff.Client, other));
        await DoneAsync(ListForAllAsync(staff.Client, other));
        await DoneAsync(ListForAllAsync(staff.Client, other));

        // The next refresh still does not find it, and leaves the decision of the team alone.
        await api.RefreshAsync(staff, Cafe(2, "Beans"), Cafe(3, "Corner"), Cafe(4, "Deck"));
        Assert.Empty(await WaitingAsync(staff.Client));
        using var later = await api.People.AgainAsync(asha);
        Assert.Equal(["Attic", "Beans", "Corner", "Deck"], await NamesAsync(later.Client));
    }

    [Fact]
    public async Task ALostPlaceThatNobodyUsesDoesNotWaitAsync()
    {
        await EmptyQueueAsync();
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1), Cafe(2), Cafe(3), Cafe(4));
        using var staff = await StaffAsync(api.People.Api);
        await api.RefreshAsync(staff, Cafe(2), Cafe(3), Cafe(4));
        Assert.Empty(await WaitingAsync(staff.Client));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = await StartAsync();
        await AssertStaffOnlyAsync(api.People.Api, client => ListForAllAsync(client, Guid.NewGuid()));
        using var staff = await StaffAsync(api.People.Api);
        await RefusedAsync(ListForAllAsync(staff.Client, Guid.NewGuid()), HttpStatusCode.NotFound, "not_found");
    }
}
