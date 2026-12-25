using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.PhonesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SaveQuietHours: all four values at once, kept also while the hours are off.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SaveQuietHoursTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        await DoneAsync(SaveQuietAsync(asha.Client, Quiet(from: "23:30", until: "06:15", timeZone: "Asia/Dubai")));
        await DoneAsync(SaveQuietAsync(asha.Client, Quiet(isOn: false, "23:30", "06:15", "Asia/Dubai")));
        using var response = await GetAsync(asha.Client, QuietHours);
        Assert.Equal(Quiet(isOn: false, "23:30", "06:15", "Asia/Dubai").ToJsonString(),
            (await AccountNamesApi.OkAsync(response)).ToJsonString());

        // Somebody who only chose hours still hears about everything else.
        using var settings = await SettingsAsync(asha.Client);
        Assert.Equal(AllBut().ToJsonString(), (await AccountNamesApi.OkAsync(settings)).ToJsonString());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => SaveQuietAsync(client, Quiet()));
        using var asha = await people.HiddenAsync();
        foreach (var (quiet, field) in new[]
        {
            (Quiet(from: "7"), "from"), (Quiet(from: "24:00"), "from"), (Quiet(from: "22:00:30"), "from"),
            (Quiet(until: "late"), "until"), (Quiet(from: "22:00", until: "22:00"), "until"),
            (Quiet(timeZone: "Nepal Standard Time"), "timeZone"), (Quiet(timeZone: "asia/kathmandu"), "timeZone"),
            (Quiet(timeZone: "+05:45"), "timeZone")
        })
        {
            await RefusedAsync(quiet, field);
        }

        foreach (var name in Quiet().Select(item => item.Key).ToArray())
        {
            var incomplete = Quiet();
            incomplete.Remove(name);
            await RefusedAsync(incomplete, name);
        }

        async Task RefusedAsync(System.Text.Json.Nodes.JsonObject quiet, string field)
        {
            using var refused = await SaveQuietAsync(asha.Client, quiet);
            var problem = await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
            Assert.Equal(field, problem["field"]!.GetValue<string>());
        }
    }
}
