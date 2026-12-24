using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>UpdateCommunity: the owner and admins change what it says.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class UpdateCommunityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await DraftedAsync(asha.Client);
        await DoneAsync(UpdateAsync(asha.Client, id, Plan(("name", "Hill walkers"), ("scope", "global"), ("areaCode", null))));
        Assert.Equal("Hill walkers", await CardAsync(asha.Client, id, "name"));
        Assert.Null(await CardAsync(asha.Client, id, "area"));

        await DoneAsync(ActAsync(asha.Client, id, "publish"));
        await StaffApi.OwnerAsync("SELECT wecan.decide_check($1, true, NULL, NULL, now())", await CheckOfAsync(id));
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "admin"));
        await DoneAsync(UpdateAsync(bikash.Client, id, Plan(("rules", "Come on time."))));
        Assert.Equal("Come on time.", (await OpenedAsync(asha.Client, id))["rules"]!.GetValue<string>());
        Assert.Equal("active", await CardAsync(asha.Client, id, "status"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => UpdateAsync(client, Guid.NewGuid(), Plan()));
        await AssertNeedsRoleAsync(people, ownerOnly: false, (client, id, _) => UpdateAsync(client, id, Plan()));
        var closed = await DraftedAsync(asha.Client);
        await RefusedAsync(UpdateAsync(asha.Client, closed, Plan(("category", "no-such-thing"))), HttpStatusCode.BadRequest,
            "invalid_input");
        await RefusedAsync(UpdateAsync(asha.Client, closed, Plan(("description", "Write to me@example.com"))),
            HttpStatusCode.BadRequest, "contact_details_not_allowed");
        await DoneAsync(ActAsync(asha.Client, closed, "close"));
        await ConflictAsync(UpdateAsync(asha.Client, closed, Plan()), "community_closed");
    }
}
