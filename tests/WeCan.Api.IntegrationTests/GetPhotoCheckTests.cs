using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.PhotosApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetPhotoCheck: a waiting photo is in the list and opens with the person's other photos.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetPhotoCheckTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await EmptyQueueAsync();
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var main = Ids(await ListAsync(asha.Client)).Single();
        var waiting = await UploadedAsync(asha.Client, main);

        using (var queue = await GetAsync(staff.Client, Queue))
        {
            var item = Assert.Single((await OkAsync(queue))["items"]!.AsArray())!;
            Assert.Equal("photo", item["type"]!.GetValue<string>());
            Assert.Equal(waiting, item["itemId"]!.GetValue<Guid>());
            Assert.Equal(asha.Id, item["userId"]!.GetValue<Guid>());
            Assert.Null(item["targetType"]);
            Assert.False(item["urgent"]!.GetValue<bool>());
        }

        using var response = await GetAsync(staff.Client, $"{Checks}/{waiting}");
        var check = await OkAsync(response);
        Assert.Equal(asha.Id, check["person"]!["userId"]!.GetValue<Guid>());
        Assert.Equal("waiting", check["photo"]!["state"]!.GetValue<string>());
        Assert.StartsWith("https://", check["photo"]!["links"]!["large"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(main, check["replaces"]!.GetValue<Guid>());
        Assert.Equal(main, Assert.Single(check["others"]!.AsArray())!["id"]!.GetValue<Guid>());

        // The account shows the same photos.
        using var account = await GetAsync(staff.Client, Account(asha.Id));
        Assert.Equal([main, waiting], Ids(Photos(await OkAsync(account))));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        var waiting = await UploadedAsync(asha.Client);
        await AssertStaffOnlyAsync(people.Api, client => GetAsync(client, $"{Checks}/{waiting}"));

        using var staff = await StaffAsync(people.Api);
        await LinkAsync(staff, asha.Id);
        foreach (var id in new[] { waiting, Guid.NewGuid() })
        {
            using var missing = await GetAsync(staff.Client, $"{Checks}/{id}");
            await AssertProblemAsync(missing, HttpStatusCode.NotFound, "not_found");
        }
    }
}
