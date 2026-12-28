using Xunit;
using static WeCan.Api.IntegrationTests.BandApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DisconnectBand: ends the pairing of the caller only, and keeps the permissions.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DisconnectBandTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (asha, _, ashaId) = await AccountNamesApi.SignedInAsync(api, Scope);
        var (bikash, _, _) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (asha)
        using (bikash)
        {
            await DoneAsync(DisconnectAsync(asha));
            await ConnectedAsync(asha);
            var other = await ConnectedAsync(bikash);
            await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", ashaId);
            await DoneAsync(DisconnectAsync(asha));
            await DoneAsync(DisconnectAsync(asha));
            Assert.Equal("band_permissions", await TablesAsync(ashaId));
            Assert.Equal(other, (await BandAsync(bikash))["connection"]!["connectionId"]!.GetValue<Guid>());
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, DisconnectAsync);
    }
}
