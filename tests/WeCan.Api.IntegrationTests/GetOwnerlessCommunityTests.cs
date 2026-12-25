using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetOwnerlessCommunity: a community that lost its owner waits for staff.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetOwnerlessCommunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        await ModerationApi.EmptyQueueAsync();
        using var staff = await StaffApi.StaffAsync(people.Api);
        var id = await OwnerlessAsync(people, asha, bikash, chandra);
        var item = Assert.Single(await ItemsAsync(DiscoveryProfileApi.GetAsync(staff.Client, ModerationApi.Queue)))!;
        Assert.Equal("ownerless_community", item["type"]!.GetValue<string>());
        Assert.Equal(id, item["itemId"]!.GetValue<Guid>());

        using var response = await DiscoveryProfileApi.GetAsync(staff.Client, $"{Ownerless}/{id}");
        var opened = await AccountNamesApi.OkAsync(response);
        Assert.Equal("Lakeside walkers", opened["name"]!.GetValue<string>());
        Assert.Equal(asha.Id, opened["formerOwner"]!["userId"]!.GetValue<Guid>());
        Assert.Equal(3, opened["members"]!.GetValue<int>());
        Assert.Equal(CommunityRules.ReadOnlyFor,
            opened["closesAt"]!.GetValue<DateTimeOffset>() - opened["readOnlySince"]!.GetValue<DateTimeOffset>());
        Assert.Equal([bikash.Id, chandra.Id],
            opened["candidates"]!.AsArray().Select(one => one!["person"]!["userId"]!.GetValue<Guid>()).ToHashSet());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var active = await OpenedByStaffAsync(people, asha.Client);
        await StaffApi.AssertStaffOnlyAsync(people.Api,
            client => DiscoveryProfileApi.GetAsync(client, $"{Ownerless}/{active}"));
        using var staff = await StaffApi.StaffAsync(people.Api);
        await NotFoundAsync(DiscoveryProfileApi.GetAsync(staff.Client, $"{Ownerless}/{active}"));
        var id = await OwnerlessAsync(people, bikash);
        await ModerationApi.LinkAsync(staff, bikash.Id);
        await NotFoundAsync(DiscoveryProfileApi.GetAsync(staff.Client, $"{Ownerless}/{id}"));
    }
}
