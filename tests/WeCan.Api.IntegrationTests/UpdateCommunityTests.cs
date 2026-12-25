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
        Assert.False(await ChangedAsync(asha.Client, id,
            Plan(("name", "Hill walkers"), ("scope", "global"), ("areaCode", null))));
        Assert.Equal("Hill walkers", await CardAsync(asha.Client, id, "name"));
        Assert.Null(await CardAsync(asha.Client, id, "area"));

        await DoneAsync(ActAsync(asha.Client, id, "publish"));
        await StaffApi.OwnerAsync("SELECT wecan.decide_check($1, true, NULL, NULL, now())", await CheckOfAsync(id));
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "admin"));
        using var chandra = await people.VisibleAsync();
        await JoinedAsync(chandra.Client, id);

        // An admin changes the rules, and members read the approved ones until staff decide.
        var plan = Plan(("name", "Hill walkers"), ("scope", "global"), ("areaCode", null), ("rules", "Come on time."));
        Assert.True(await ChangedAsync(bikash.Client, id, plan));
        var waiting = await OpenedAsync(chandra.Client, id);
        Assert.Equal("Be kind. Leave no waste.", waiting["rules"]!.GetValue<string>());
        Assert.Null(waiting["change"]);
        Assert.Equal("Come on time.", (await OpenedAsync(asha.Client, id))["change"]!["rules"]!.GetValue<string>());
        using var staff = await StaffApi.StaffAsync(people.Api);
        var check = await CheckOfAsync(id);
        using (var response = await DiscoveryProfileApi.GetAsync(staff.Client, $"{Checks}/{check}"))
        {
            var opened = await AccountNamesApi.OkAsync(response);
            Assert.Equal(("Come on time.", "Be kind. Leave no waste."), (opened["content"]!["rules"]!.GetValue<string>(),
                opened["current"]!["rules"]!.GetValue<string>()));
        }

        await ModerationApi.DecidedAsync(staff.Client, $"{Checks}/{check}/approval", []);
        Assert.Equal("Come on time.", (await OpenedAsync(chandra.Client, id))["rules"]!.GetValue<string>());
        Assert.Equal("active", await CardAsync(asha.Client, id, "status"));
        Assert.Contains("community_changed", await ToldAsync(people, chandra.Client, id));
        Assert.Contains("community_changed", await ToldAsync(people, asha.Client, id));
        Assert.Contains("community_change_approved", await ToldAsync(people, bikash.Client, id));
    }

    [Fact]
    public async Task FewerPeopleSeeItAtOnceAndMoreAfterACheckAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        Assert.False(await ChangedAsync(asha.Client, id, Plan(("visibility", "private"), ("joining", "approval"))));
        Assert.Equal("private", await CardAsync(asha.Client, id, "visibility"));
        Assert.Equal("approval", await CardAsync(asha.Client, id, "joining"));
        Assert.True(await ChangedAsync(asha.Client, id, Plan(("visibility", "public"))));
        Assert.Equal("private", await CardAsync(asha.Client, id, "visibility"));

        using var staff = await StaffApi.StaffAsync(people.Api);
        await ModerationApi.DecidedAsync(staff.Client, $"{Checks}/{await CheckOfAsync(id)}/refusal",
            new JsonObject { ["message"] = "Ask your members first" });
        var refused = await OpenedAsync(asha.Client, id);
        Assert.Equal("private", refused["card"]!["visibility"]!.GetValue<string>());
        Assert.Equal("Ask your members first", refused["refusal"]!.GetValue<string>());
        Assert.Contains("community_change_refused", await ToldAsync(people, asha.Client, id));
    }

    [Fact]
    public async Task AChangeEndsWithTheRightToMakeItAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "admin"));
        Assert.True(await ChangedAsync(bikash.Client, id, Plan(("name", "Taken over"))));
        await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, "member"));
        Assert.Null((await OpenedAsync(asha.Client, id))["change"]);

        Assert.True(await ChangedAsync(asha.Client, id, Plan(("name", "Hill walkers"))));
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.content_checks WHERE target_id = $1 AND decided_at IS NULL", id));
        Assert.Equal("Lakeside walkers", await CardAsync(asha.Client, id, "name"));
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
