using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.BandApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DeleteBandData: every table of the band is emptied for the caller, and so it is when an account goes.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DeleteBandDataTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (asha, _, ashaId) = await AccountNamesApi.SignedInAsync(api, Scope);
        var (bikash, _, bikashId) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (asha)
        using (bikash)
        {
            await DoneAsync(DeleteAsync(asha));
            await FilledAsync(api, asha);
            await FilledAsync(api, bikash);

            // Each table must hold something before, or this test would not notice one that is left behind.
            var tables = await AllTablesAsync();
            Assert.Equal(tables, await TablesAsync(ashaId));
            await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", ashaId);
            await DoneAsync(DeleteAsync(asha));
            await DoneAsync(DeleteAsync(asha));
            Assert.Equal("", await TablesAsync(ashaId));
            Assert.Equal(tables, await TablesAsync(bikashId));
            foreach (var type in new[] { HealthData, Collection })
            {
                Assert.Equal(1, await ConsentsAsync(api.Registration, ashaId, type, 4));
                Assert.Equal(0, await ConsentsAsync(api.Registration, bikashId, type, 4));
            }
        }
    }

    [Fact]
    public async Task ACompletedAccountDeletionTakesTheBandAlongAsync()
    {
        await using var api = new SignInApi();
        var (client, email, userId) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            await FilledAsync(api, client);
            Assert.Equal(await AllTablesAsync(), await TablesAsync(userId));
            await AccountDeletionApi.ScheduleAsync(api.Registration, email);
            api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
            await AccountDeletionApi.CompleteDueAsync(api.Registration);
            Assert.Equal("", await TablesAsync(userId));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, DeleteAsync);
    }

    /// <summary>Leaves something in every table of the band.</summary>
    private static async Task FilledAsync(SignInApi api, HttpClient client)
    {
        var (connection, midnight) = await WornAsync(api, client);
        await SavedAsync(client, connection, [Steps(midnight, 10)], [Rate(midnight, 70)]);
    }
}
