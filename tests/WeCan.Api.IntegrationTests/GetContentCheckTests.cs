using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetContentCheck: a waiting community is in the list and opens as it was sent.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetContentCheckTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();

        await ModerationApi.EmptyQueueAsync();
        using var staff = await StaffApi.StaffAsync(people.Api);
        var (id, check) = await SentToStaffAsync(asha.Client, ("visibility", "private"));
        var item = Assert.Single(await ItemsAsync(DiscoveryProfileApi.GetAsync(staff.Client, ModerationApi.Queue)))!;
        Assert.Equal("content_check", item["type"]!.GetValue<string>());
        Assert.Equal("community", item["targetType"]!.GetValue<string>());
        Assert.Equal(check, item["itemId"]!.GetValue<Guid>());
        Assert.Equal(asha.Id, item["userId"]!.GetValue<Guid>());

        using var response = await DiscoveryProfileApi.GetAsync(staff.Client, $"{Checks}/{check}");
        var opened = await AccountNamesApi.OkAsync(response);
        Assert.Equal(id, opened["targetId"]!.GetValue<Guid>());
        Assert.Equal(asha.Id, opened["owner"]!["userId"]!.GetValue<Guid>());
        Assert.Equal(0, opened["refusedBefore"]!.GetValue<int>());
        var content = opened["content"]!;
        Assert.Equal("Lakeside walkers", content["title"]!.GetValue<string>());
        Assert.Equal("Be kind. Leave no waste.", content["rules"]!.GetValue<string>());
        Assert.StartsWith("Pokhara", content["area"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(("local", "private", "open"), (content["scope"]!.GetValue<string>(),
            content["visibility"]!.GetValue<string>(), content["joining"]!.GetValue<string>()));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var (_, check) = await SentToStaffAsync(asha.Client);
        await StaffApi.AssertStaffOnlyAsync(people.Api,
            client => DiscoveryProfileApi.GetAsync(client, $"{Checks}/{check}"));
        using var staff = await StaffApi.StaffAsync(people.Api);
        await NotFoundAsync(DiscoveryProfileApi.GetAsync(staff.Client, $"{Checks}/{Guid.NewGuid()}"));
        await ModerationApi.LinkAsync(staff, asha.Id);
        await NotFoundAsync(DiscoveryProfileApi.GetAsync(staff.Client, $"{Checks}/{check}"));
    }
}
