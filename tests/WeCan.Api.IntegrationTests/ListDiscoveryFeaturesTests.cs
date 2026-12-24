using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListDiscoveryFeatures: only what an operator turned on, and a change that spreads without a restart.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListDiscoveryFeaturesTests
{
    private const string FeaturesRoute = "/api/v1/discovery/features";

    private static async Task<string[]> OpenAsync(HttpClient client)
    {
        using var response = await GetAsync(client, FeaturesRoute);
        return Strings((await OkAsync(response))["features"]);
    }

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            Assert.Empty(await OpenAsync(client));
            try
            {
                await api.Registration.ExecuteAsync(
                    "UPDATE wecan.feature_switches SET is_on = true WHERE feature IN (6, 1)");
                // The answer is kept for 15 seconds, so the database is not asked on every request.
                Assert.Empty(await OpenAsync(client));
                api.Registration.Clock.Advance(TimeSpan.FromSeconds(15));
                Assert.Equal(["people", "places"], await OpenAsync(client));
            }
            finally
            {
                await api.Registration.ExecuteAsync("UPDATE wecan.feature_switches SET is_on = false");
            }

            api.Registration.Clock.Advance(TimeSpan.FromSeconds(15));
            Assert.Empty(await OpenAsync(client));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => GetAsync(client, FeaturesRoute));
    }
}
