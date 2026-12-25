using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>NameCommunityOwner: staff give a community a new owner, and it goes on.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class NameCommunityOwnerTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        using var staff = await StaffApi.StaffAsync(people.Api);
        var id = await OwnerlessAsync(people, asha, bikash);
        Assert.NotNull((await OpenedAsync(chandra.Client, id))["closesAt"]);
        await ConflictAsync(ActAsync(chandra.Client, id, "join"), "read_only");
        var body = new JsonObject { ["userId"] = bikash.Id, ["reason"] = "Longest member" };
        await ModerationApi.DecidedAsync(staff.Client, $"{Ownerless}/{id}/owner", body);
        Assert.Equal("owner", await CardAsync(bikash.Client, id, "role"));
        Assert.Equal("active", await CardAsync(bikash.Client, id, "status"));
        Assert.Contains("community_role_changed", await ToldAsync(people, bikash.Client, id));
        Assert.Equal("accepted", await JoinedAsync(chandra.Client, id));
        Assert.Equal($"19 {staff.Id} 0 Longest member", await ModerationApi.LastDecisionAsync(bikash.Id));
        await ModerationApi.RefusedAsync(staff.Client, $"{Ownerless}/{id}/owner", body, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OwnerlessAsync(people, asha, bikash);
        JsonObject Body(Guid userId, string reason = "Why") => new() { ["userId"] = userId, ["reason"] = reason };
        var route = $"{Ownerless}/{id}/owner";
        await StaffApi.AssertStaffOnlyAsync(people.Api, client => StaffApi.PostAsync(client, route, Body(bikash.Id)));
        using var staff = await StaffApi.StaffAsync(people.Api);
        await ModerationApi.RefusedAsync(staff.Client, route, Body(bikash.Id, " "), HttpStatusCode.BadRequest,
            "invalid_input", "reason");
        await ModerationApi.RefusedAsync(staff.Client, route, Body(chandra.Id), HttpStatusCode.NotFound, "not_found");
        await ModerationApi.RefusedAsync(staff.Client, route, Body(asha.Id), HttpStatusCode.NotFound, "not_found");
        await ModerationApi.LinkAsync(staff, bikash.Id);
        await ModerationApi.RefusedAsync(staff.Client, route, Body(bikash.Id), HttpStatusCode.Forbidden,
            "conflict_of_interest");
        Assert.Equal("read_only", await CardAsync(bikash.Client, id, "status"));
    }
}
