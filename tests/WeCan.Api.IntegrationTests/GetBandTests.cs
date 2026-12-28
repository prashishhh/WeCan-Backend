using Xunit;
using static WeCan.Api.IntegrationTests.BandApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetBand: nothing is allowed until the person allows it, and nobody else's band is shown.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetBandTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (asha, _, _) = await AccountNamesApi.SignedInAsync(api, Scope);
        var (bikash, _, _) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (asha)
        using (bikash)
        {
            var before = await BandAsync(asha);
            Assert.Equal([HealthData, Collection],
                before["permissions"]!.AsArray().Select(item => item!["type"]!.GetValue<string>()));
            Assert.All(before["permissions"]!.AsArray(), item =>
            {
                Assert.False(item!["given"]!.GetValue<bool>());
                Assert.Null(item["givenAt"]);
                Assert.False(item["needsRenewal"]!.GetValue<bool>());
                Assert.StartsWith("https://", item["document"]!["url"]!.GetValue<string>(), StringComparison.Ordinal);
            });
            Assert.Null(before["connection"]);

            var connection = await ConnectedAsync(asha);
            var after = await BandAsync(asha);
            Assert.All(after["permissions"]!.AsArray(), item =>
            {
                Assert.True(item!["given"]!.GetValue<bool>());
                Assert.NotNull(item["givenAt"]);
            });
            Assert.Equal(connection, after["connection"]!["connectionId"]!.GetValue<Guid>());
            Assert.Equal("hk50", after["connection"]!["model"]!.GetValue<string>());
            Assert.Equal("HK50_1.00.01", after["connection"]!["firmwareVersion"]!.GetValue<string>());

            Assert.Equal(before.ToJsonString(), (await BandAsync(bikash)).ToJsonString());
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, ReadAsync);
        await AssertNotEligibleAsync(api, ReadAsync);
    }
}
