using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListCommunityMembers: members see each other, and outsiders nobody.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListCommunityMembersTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await JoinedAsync(bikash.Client, id);
        await DiscoveryProfileApi.VisibilityAsync(bikash.Client, false);
        await RoleRequiredAsync(MembersAsync(chandra.Client, id, "?status=accepted"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await JoinedAsync(chandra.Client, id);
        var items = await ItemsAsync(MembersAsync(chandra.Client, id, "?status=accepted"));
        Assert.Equal([chandra.Id, bikash.Id, asha.Id], items.Select(item => item!["person"]!["userId"]!.GetValue<Guid>()));
        Assert.Equal(["member", "member", "owner"], items.Select(item => item!["role"]!.GetValue<string>()));
        Assert.Null(items[1]!["person"]!["username"]);
        Assert.NotNull(items[2]!["person"]!["username"]);

        using var first = await MembersAsync(chandra.Client, id, "?status=accepted&limit=2");
        var cursor = (await AccountNamesApi.OkAsync(first))["nextCursor"]!.GetValue<string>();
        var rest = await ItemsAsync(MembersAsync(chandra.Client, id, "?status=accepted&limit=2&cursor=" + cursor));
        Assert.Equal(asha.Id, Assert.Single(rest)!["person"]!["userId"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => MembersAsync(client, Guid.NewGuid(), "?status=accepted"));
        await AssertNeedsRoleAsync(people, ownerOnly: false, (client, id, _) => MembersAsync(client, id, "?status=banned"));
        var id = await DraftedAsync(asha.Client);
        await NotFoundAsync(MembersAsync(bikash.Client, id, "?status=accepted"));
        foreach (var query in new[] { "", "?status=left", "?status=accepted&limit=51" })
        {
            await RefusedAsync(MembersAsync(asha.Client, id, query), HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
