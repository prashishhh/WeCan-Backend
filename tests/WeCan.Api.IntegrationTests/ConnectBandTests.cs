using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.BandApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ConnectBand: one band, only with both permissions, and a repeated request connects nothing twice.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ConnectBandTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, _, _) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            var connection = await ConnectedAsync(client);
            var first = (await BandAsync(client))["connection"]!;
            api.Registration.Clock.Advance(TimeSpan.FromMinutes(5));
            await DoneAsync(ConnectAsync(client, connection, firmwareVersion: "HK50_1.00.02"));
            var again = (await BandAsync(client))["connection"]!;
            Assert.Equal("HK50_1.00.02", again["firmwareVersion"]!.GetValue<string>());
            Assert.Equal(first["connectedAt"]!.ToJsonString(), again["connectedAt"]!.ToJsonString());

            // Another band waits until this one is disconnected. A band need not report its firmware.
            using (var second = await ConnectAsync(client, Guid.NewGuid()))
            {
                await DiscoveryProfileApi.AssertProblemAsync(second, HttpStatusCode.Conflict, "band_already_connected");
            }

            await DoneAsync(DisconnectAsync(client));
            var next = Guid.NewGuid();
            await DoneAsync(ConnectAsync(client, next, firmwareVersion: null));
            var replaced = (await BandAsync(client))["connection"]!;
            Assert.Equal(next, replaced["connectionId"]!.GetValue<Guid>());
            Assert.Null(replaced["firmwareVersion"]);
        }
    }

    [Fact]
    public async Task TwoBandsAtOnceConnectOnlyOneAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            await GiveAsync(client, HealthData);
            await GiveAsync(client, Collection);
            var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => ConnectAsync(client, Guid.NewGuid())));
            Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.NoContent);
            Assert.Equal(5, answers.Count(answer => answer.StatusCode == HttpStatusCode.Conflict));
            Array.ForEach(answers, answer => answer.Dispose());

            // Whichever comes last, a band is never left connected without a permission.
            for (var i = 0; i < 5; i++)
            {
                await DoneAsync(DisconnectAsync(client));
                await GiveAsync(client, HealthData);
                var connecting = ConnectAsync(client, Guid.NewGuid());
                await DoneAsync(PermitAsync(client, HealthData, given: false));
                (await connecting).Dispose();
                Assert.Equal("band_permissions", await TablesAsync(userId));
            }
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => ConnectAsync(client, Guid.NewGuid()));
        await AssertNotEligibleAsync(api, client => ConnectAsync(client, Guid.NewGuid()));

        var (client, _, userId) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            foreach (var given in new[] { "", HealthData })
            {
                if (given.Length > 0)
                {
                    await GiveAsync(client, given);
                }

                using var early = await ConnectAsync(client, Guid.NewGuid());
                await DiscoveryProfileApi.AssertProblemAsync(early, HttpStatusCode.Conflict, "permission_required");
            }

            await GiveAsync(client, Collection);
            foreach (var (call, field) in new[]
            {
                (ConnectAsync(client, null), "connectionId"), (ConnectAsync(client, Guid.Empty), "connectionId"),
                (ConnectAsync(client, Guid.NewGuid(), model: null), "model"),
                (ConnectAsync(client, Guid.NewGuid(), model: "hk99"), "model"),
                (ConnectAsync(client, Guid.NewGuid(), firmwareVersion: ""), "firmwareVersion"),
                (ConnectAsync(client, Guid.NewGuid(), firmwareVersion: "Asha's band"), "firmwareVersion"),
                (ConnectAsync(client, Guid.NewGuid(), firmwareVersion: new string('1', 41)), "firmwareVersion")
            })
            {
                using var refused = await call;
                var problem = await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
                Assert.Equal(field, problem["field"]!.GetValue<string>());
            }

            Assert.Equal("band_permissions", await TablesAsync(userId));
        }
    }
}
