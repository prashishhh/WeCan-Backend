using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>A listing in the hands of staff.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class OpportunityCheckTests
{
    [Fact]
    public async Task StaffReadItAsItWasSentAndApproveItAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        await ModerationApi.EmptyQueueAsync();
        using var staff = await StaffApi.StaffAsync(people.Api);
        var id = await DraftedAsync(asha.Client);
        await PublishAsync(asha.Client, id);
        var item = Assert.Single(await ItemsAsync(DiscoveryProfileApi.GetAsync(staff.Client, ModerationApi.Queue)))!;
        Assert.Equal(("content_check", "opportunity"),
            (item["type"]!.GetValue<string>(), item["targetType"]!.GetValue<string>()));
        var route = $"{CommunitiesApi.Checks}/{item["itemId"]!.GetValue<Guid>()}";
        using var response = await DiscoveryProfileApi.GetAsync(staff.Client, route);
        var opened = await AccountNamesApi.OkAsync(response);
        Assert.Equal((id, asha.Id),
            (opened["targetId"]!.GetValue<Guid>(), opened["owner"]!["userId"]!.GetValue<Guid>()));
        var content = opened["content"]!;
        Assert.Equal(("Photographer wanted", "Project collaboration", "in_person"),
            (content["title"]!.GetValue<string>(), content["category"]!.GetValue<string>(),
                content["workArrangement"]!.GetValue<string>()));
        Assert.Equal(["Photography", "Writing"], content["skills"]!.AsArray().Select(name => name!.GetValue<string>()));
        Assert.StartsWith("Pokhara", content["area"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Null(content["closesAt"]);
        Assert.Null(content["venue"]);

        await ModerationApi.DecidedAsync(staff.Client, route + "/approval", []);
        Assert.Equal("published", await CardAsync(asha.Client, id, "status"));
        Assert.Equal(["opportunity_approved"], await ToldAsync(people, asha.Client, id));
    }

    [Fact]
    public async Task ARefusalTellsThePublisherWhyAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        using var staff = await StaffApi.StaffAsync(people.Api);
        var id = await DraftedAsync(asha.Client);
        await PublishAsync(asha.Client, id);
        await ModerationApi.DecidedAsync(staff.Client,
            $"{CommunitiesApi.Checks}/{await CommunitiesApi.CheckOfAsync(id)}/refusal",
            new JsonObject { ["message"] = "No requests for money." });
        Assert.Equal("No requests for money.", (await OpenedAsync(asha.Client, id))["refusal"]!.GetValue<string>());
        Assert.Equal(["opportunity_refused"], await ToldAsync(people, asha.Client, id));
    }

    [Fact]
    public async Task OneDecisionWinsAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();

        using var staff = await StaffApi.StaffAsync(people.Api);
        var id = await DraftedAsync(asha.Client);
        await PublishAsync(asha.Client, id);
        var check = $"{CommunitiesApi.Checks}/{await CommunitiesApi.CheckOfAsync(id)}";
        var answers = await Task.WhenAll(StaffApi.PostAsync(staff.Client, check + "/approval", []),
            StaffApi.PostAsync(staff.Client, check + "/refusal", new JsonObject { ["message"] = "Not this one" }),
            ActAsync(asha.Client, id, "close"));
        Assert.Equal(HttpStatusCode.NoContent, answers[2].StatusCode);
        Assert.InRange(answers.Take(2).Count(answer => answer.StatusCode == HttpStatusCode.NoContent), 0, 1);
        Array.ForEach(answers, answer => answer.Dispose());
        Assert.Equal("closed", await CardAsync(asha.Client, id, "status"));
    }

    [Fact]
    public async Task AReportedListingIsTakenDownAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var draft = await DraftedAsync(asha.Client);
        await NotFoundAsync(SafetyApi.ReportAsync(bikash.Client, draft, "scam", targetType: "opportunity"));
        var id = await PublishedAsync(people, asha.Client, ("description", "Earn a lot from home."));
        await NotFoundAsync(SafetyApi.ReportAsync(asha.Client, id, "scam", targetType: "opportunity"));

        // Changing the text is no way around a report, which has what others could read.
        await UpdatedAsync(asha.Client, id, ("description", "Earn even more from home."));
        var report = await ModerationApi.ReportedAsync(bikash.Client, id, "scam", "opportunity");
        Assert.Equal("Earn a lot from home.", await StaffApi.OwnerScalarAsync<string>(
            "SELECT content_copy->>'description' FROM wecan.reports WHERE case_id = $1", report));
        using var staff = await StaffApi.StaffAsync(people.Api);
        await ModerationApi.DecidedAsync(staff.Client, ModerationApi.Removal(report),
            new JsonObject { ["rule"] = "scam", ["reason"] = "Promises an income" });
        await NotFoundAsync(OpportunitiesApi.GetAsync(asha.Client, id));
        await NotFoundAsync(ActAsync(asha.Client, id, "publish"));
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.content_checks WHERE target_id = $1 AND decided_at IS NULL", id));
    }
}
