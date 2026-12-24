using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RefuseContent: the owner reads why, changes it and sends it again.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RefuseContentTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();

        using var staff = await StaffApi.StaffAsync(people.Api);
        var (id, check) = await SentToStaffAsync(asha.Client);
        await ModerationApi.DecidedAsync(staff.Client, $"{Checks}/{check}/refusal",
            new JsonObject { ["message"] = "Please say what you do together." });
        var opened = await OpenedAsync(asha.Client, id);
        Assert.Equal("draft", opened["card"]!["status"]!.GetValue<string>());
        Assert.Equal("Please say what you do together.", opened["refusal"]!.GetValue<string>());
        Assert.Equal(["community_refused"], await ToldAsync(people, asha.Client, id));

        await DoneAsync(UpdateAsync(asha.Client, id, Plan(("description", "We walk every Saturday at six."))));
        await DoneAsync(ActAsync(asha.Client, id, "publish"));
        Assert.Null((await OpenedAsync(asha.Client, id))["refusal"]);
        using var response = await DiscoveryProfileApi.GetAsync(staff.Client, $"{Checks}/{await CheckOfAsync(id)}");
        var again = await AccountNamesApi.OkAsync(response);
        Assert.Equal(1, again["refusedBefore"]!.GetValue<int>());
        Assert.Equal("We walk every Saturday at six.", again["content"]!["description"]!.GetValue<string>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();

        var (_, check) = await SentToStaffAsync(asha.Client);
        var body = new JsonObject { ["message"] = "No" };
        await StaffApi.AssertStaffOnlyAsync(people.Api,
            client => StaffApi.PostAsync(client, $"{Checks}/{check}/refusal", body.DeepClone().AsObject()));
        using var staff = await StaffApi.StaffAsync(people.Api);
        await ModerationApi.RefusedAsync(staff.Client, $"{Checks}/{check}/refusal", new JsonObject { ["message"] = " " },
            HttpStatusCode.BadRequest, "invalid_input", "message");
        await ModerationApi.RefusedAsync(staff.Client, $"{Checks}/{Guid.NewGuid()}/refusal", body, HttpStatusCode.NotFound,
            "not_found");
    }
}
