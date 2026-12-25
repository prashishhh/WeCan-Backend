using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.PhonesApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetQuietHours: off with a suggestion until the person chooses.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetQuietHoursTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        await AssertQuietAsync(Quiet(isOn: false, "22:00", "07:00"));

        // The switches are stored beside the hours, and saving them changes no hours.
        await SafetyApi.DoneAsync(PhonesApi.SaveAsync(asha.Client, AllBut("requests")));
        await AssertQuietAsync(Quiet(isOn: false, "22:00", "07:00"));
        await SafetyApi.DoneAsync(SaveQuietAsync(asha.Client, Quiet()));
        await SafetyApi.DoneAsync(PhonesApi.SaveAsync(asha.Client, AllBut("messages")));
        await AssertQuietAsync(Quiet());

        async Task AssertQuietAsync(System.Text.Json.Nodes.JsonObject expected)
        {
            using var response = await GetAsync(asha.Client, QuietHours);
            Assert.Equal(expected.ToJsonString(), (await AccountNamesApi.OkAsync(response)).ToJsonString());
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => GetAsync(client, QuietHours));
    }
}
