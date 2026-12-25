using System.Net;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.FeatureSwitchDeskApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SetFeatureSwitch: a manager opens and closes a feature for everybody, on record.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SetFeatureSwitchTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        var (person, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        using (person)
        {
            try
            {
                Assert.Empty(await OpenAsync(person));
                using (var opened = await SetAsync(manager.Client, "people", isOn: true, reason: "Launch day"))
                {
                    var body = await OkAsync(opened);
                    Assert.Equal("people", body["feature"]!.GetValue<string>());
                    Assert.True(body["isOn"]!.GetValue<bool>());
                    Assert.Equal("Launch day", body["reason"]!.GetValue<string>());
                }

                // Every server follows within 15 seconds, for opening and for closing.
                api.Registration.Clock.Advance(TimeSpan.FromSeconds(15));
                Assert.Equal(["people"], await OpenAsync(person));
                using (var closed = await SetAsync(manager.Client, "people", isOn: false, reason: "A fault"))
                {
                    Assert.False((await OkAsync(closed))["isOn"]!.GetValue<bool>());
                }

                api.Registration.Clock.Advance(TimeSpan.FromSeconds(15));
                Assert.Empty(await OpenAsync(person));
            }
            finally
            {
                await CloseAllAsync(api);
            }
        }

        // Who, what, when and why stay on record.
        using var record = await GetAsync(manager.Client, $"/api/v1/staff/actions?staffId={manager.Id}");
        Assert.Equal(
            [("feature_closed", "people", "A fault"), ("feature_opened", "people", "Launch day")],
            (await OkAsync(record))["items"]!.AsArray().Where(item => item!["feature"] is not null)
                .Select(item => (item!["action"]!.GetValue<string>(), item["feature"]!.GetValue<string>(),
                    item["reason"]!.GetValue<string>())));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertManagerOnlyAsync(api, client => SetAsync(client, "events", isOn: true));
        using var manager = await ManagerAsync(api);
        foreach (var (confirm, reason, field) in new[]
        {
            ("places", "Launch day", "confirm"), ("", "Launch day", "confirm"), ("Events", "Launch day", "confirm"),
            ("events", " ", "reason"), ("events", new string('a', 501), "reason")
        })
        {
            using var refused = await SetAsync(manager.Client, "events", isOn: true, confirm, reason);
            var problem = await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
            Assert.Equal(field, problem["field"]!.GetValue<string>());
        }

        using (var unknown = await SetAsync(manager.Client, "payments", isOn: true))
        {
            await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "not_found");
        }

        using (var same = await SetAsync(manager.Client, "events", isOn: false))
        {
            await AssertProblemAsync(same, HttpStatusCode.Conflict, "already_set");
        }

        Assert.Equal(0, await OwnerScalarAsync<long>("SELECT count(*) FROM wecan.feature_switches WHERE is_on"));
        Assert.Equal(0, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.staff_actions WHERE feature IS NOT NULL AND staff_id = $1", manager.Id));
    }

    [Fact]
    public async Task OnlyOneOfTwoEqualChangesCountsAsync()
    {
        await using var api = new SignInApi();
        using var first = await ManagerAsync(api);
        using var second = await ManagerAsync(api);
        try
        {
            var answers = await Task.WhenAll(SetAsync(first.Client, "now", isOn: true),
                SetAsync(second.Client, "now", isOn: true));
            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict],
                answers.Select(answer => answer.StatusCode).Order());
            foreach (var answer in answers)
            {
                answer.Dispose();
            }

            Assert.Equal(1, await OwnerScalarAsync<long>(
                "SELECT count(*) FROM wecan.staff_actions WHERE kind = $1 AND staff_id IN ($2, $3)",
                (short)StaffActionKind.FeatureOpened, first.Id, second.Id));
        }
        finally
        {
            await CloseAllAsync(api);
        }
    }

    private static async Task<string[]> OpenAsync(HttpClient client)
    {
        using var response = await GetAsync(client, "/api/v1/discovery/features");
        return Strings((await OkAsync(response))["features"]);
    }
}
