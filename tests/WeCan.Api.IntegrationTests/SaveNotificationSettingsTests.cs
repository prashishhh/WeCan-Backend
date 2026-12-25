using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.PhonesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SaveNotificationSettings: all six switches at once, and the last save counts.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SaveNotificationSettingsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        await DoneAsync(PhonesApi.SaveAsync(asha.Client, AllBut("requests")));
        await DoneAsync(PhonesApi.SaveAsync(asha.Client, AllBut("invitations", "answers", "changes")));
        using var response = await SettingsAsync(asha.Client);
        Assert.Equal(AllBut("invitations", "answers", "changes").ToJsonString(),
            (await AccountNamesApi.OkAsync(response)).ToJsonString());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => PhonesApi.SaveAsync(client, AllBut()));

        using var asha = await people.HiddenAsync();
        foreach (var name in AllBut().Select(item => item.Key))
        {
            var incomplete = AllBut();
            incomplete.Remove(name);
            using var refused = await PhonesApi.SaveAsync(asha.Client, incomplete);
            var problem = await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
            Assert.Equal(name, problem["field"]!.GetValue<string>());
        }

        var more = AllBut();
        more["marketing"] = true;
        using var unknown = await PhonesApi.SaveAsync(asha.Client, more);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
    }
}
