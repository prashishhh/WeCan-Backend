using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ApproveContent: the community opens, its owner hears it and the decision is recorded.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ApproveContentTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        using var staff = await StaffApi.StaffAsync(people.Api);
        var (id, check) = await SentToStaffAsync(asha.Client);
        await ModerationApi.DecidedAsync(staff.Client, $"{Checks}/{check}/approval", []);
        Assert.Equal("active", await CardAsync(bikash.Client, id, "status"));
        Assert.Equal(["community_approved"], await ToldAsync(people, asha.Client, id));
        Assert.Equal($"17 {staff.Id} 8 {id}", await StaffApi.OwnerScalarAsync<string>("""
            SELECT concat_ws(' ', kind, staff_id, record_type, record_id) FROM wecan.staff_actions
            WHERE subject_user_id = $1 AND kind > 16
            """, asha.Id));
        await ModerationApi.RefusedAsync(staff.Client, $"{Checks}/{check}/approval", [], HttpStatusCode.NotFound,
            "not_found");
    }

    [Fact]
    public async Task OneDecisionWinsAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();

        using var staff = await StaffApi.StaffAsync(people.Api);
        var (id, check) = await SentToStaffAsync(asha.Client);
        var answers = await Task.WhenAll(
            StaffApi.PostAsync(staff.Client, $"{Checks}/{check}/approval", []),
            StaffApi.PostAsync(staff.Client, $"{Checks}/{check}/refusal", new JsonObject { ["message"] = "Not this one" }),
            ActAsync(asha.Client, id, "close"));
        Assert.Equal(HttpStatusCode.NoContent, answers[2].StatusCode);
        Assert.InRange(answers.Take(2).Count(answer => answer.StatusCode == HttpStatusCode.NoContent), 0, 1);
        Array.ForEach(answers, answer => answer.Dispose());
        Assert.Equal("closed", await CardAsync(asha.Client, id, "status"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var (id, check) = await SentToStaffAsync(asha.Client);
        await StaffApi.AssertStaffOnlyAsync(people.Api,
            client => StaffApi.PostAsync(client, $"{Checks}/{check}/approval", []));

        // Nobody on the team opens something of their own.
        using var staff = await StaffApi.StaffAsync(people.Api);
        await ModerationApi.LinkAsync(staff, asha.Id);
        await ModerationApi.RefusedAsync(staff.Client, $"{Checks}/{check}/approval", [], HttpStatusCode.NotFound,
            "not_found");
        await NotFoundAsync(CommunitiesApi.GetAsync(bikash.Client, id));
    }
}
