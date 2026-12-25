using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.PhonesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetNotificationSettings: everything is on until the person changes it, for them alone.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetNotificationSettingsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.HiddenAsync();
        await DoneAsync(PhonesApi.SaveAsync(bikash.Client, AllBut("messages", "reminders")));

        using var untouched = await SettingsAsync(asha.Client);
        Assert.Equal(AllBut().ToJsonString(), (await AccountNamesApi.OkAsync(untouched)).ToJsonString());
        using var changed = await SettingsAsync(bikash.Client);
        Assert.Equal(AllBut("messages", "reminders").ToJsonString(),
            (await AccountNamesApi.OkAsync(changed)).ToJsonString());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, SettingsAsync);
    }
}
