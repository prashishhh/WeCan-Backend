using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.BandApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SaveBandReadings: nothing is counted twice, and only the connected band adds something.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SaveBandReadingsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, _, _) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            var (connection, midnight) = await WornAsync(api, client);
            Assert.Null((await BandAsync(client))["connection"]!["lastSavedAt"]);
            var morning = midnight.AddHours(6);

            // The same copy twice, as when an answer was lost.
            for (var i = 0; i < 2; i++)
            {
                var saved = await SavedAsync(client, connection,
                    [Steps(morning, 400, 300, 16), Steps(morning.AddMinutes(15), 100)],
                    [Rate(morning.AddSeconds(20), 71), Rate(morning.AddMinutes(5), 90)]);
                Assert.Equal(4, saved["saved"]!.GetValue<int>());
                Assert.Equal(0, saved["ignored"]!.GetValue<int>());
                Assert.Equal(saved["lastSavedAt"]!.ToJsonString(),
                    (await BandAsync(client))["connection"]!["lastSavedAt"]!.ToJsonString());
            }

            // The running slot has grown, and an older copy arrives late.
            await SavedAsync(client, connection, [Steps(morning.AddMinutes(15), 250, 190, 9)]);
            await SavedAsync(client, connection, [Steps(morning.AddMinutes(15), 100)]);
            var day = await ShownDayAsync(client, DateOnly.FromDateTime(midnight.Date));
            Assert.Equal(650, day["steps"]!["total"]!.GetValue<int>());
            Assert.Equal(490, day["steps"]!["distanceMeters"]!.GetValue<int>());
            Assert.Equal(25, day["steps"]!["calories"]!.GetValue<int>());
            Assert.Equal(2, day["heartRate"]!["readings"]!.AsArray().Count);
        }
    }

    [Fact]
    public async Task ReadingsThatCannotBeTrueAreLeftOutAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            var (connection, midnight) = await WornAsync(api, client);
            var now = api.Registration.Clock.GetUtcNow();
            var nothing = await SavedAsync(client, connection,
                [Steps(midnight, 0), Steps(midnight, 5_001), Steps(midnight.AddMinutes(7), 10),
                    Steps(midnight.AddDays(-5), 10), Steps(midnight.AddDays(3), 10), Steps(midnight, 10, -1),
                    Steps(midnight, 10, 5, 16_000)],
                [Rate(midnight, 0), Rate(midnight, 255), Rate(midnight.AddDays(-5), 70), Rate(now.AddHours(1), 70)]);
            Assert.Equal(0, nothing["saved"]!.GetValue<int>());
            Assert.Equal(11, nothing["ignored"]!.GetValue<int>());
            Assert.Null(nothing["lastSavedAt"]);
            Assert.Equal("band_connections band_permissions", await TablesAsync(userId));

            // The good ones beside them are kept, and a time that comes twice counts once.
            var some = await SavedAsync(client, connection, [Steps(midnight, 0), Steps(midnight, 40), Steps(midnight, 60)],
                [Rate(midnight, 0), Rate(midnight.AddSeconds(5), 60), Rate(midnight.AddSeconds(50), 62)]);
            Assert.Equal(2, some["saved"]!.GetValue<int>());
            Assert.Equal(4, some["ignored"]!.GetValue<int>());
            var day = await ShownDayAsync(client, DateOnly.FromDateTime(midnight.Date));
            Assert.Equal(60, day["steps"]!["total"]!.GetValue<int>());
            Assert.Equal(62, day["heartRate"]!["average"]!.GetValue<int>());
        }
    }

    [Fact]
    public async Task AWeekFitsIntoOneRequestAsync()
    {
        await using var api = new SignInApi();
        var (client, _, _) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            var (connection, _) = await WornAsync(api, client);
            await StaffApi.OwnerScalarAsync<Guid>("""
                UPDATE wecan.band_connections SET connected_at = connected_at - interval '9 days'
                WHERE connection_id = $1 RETURNING connection_id
                """, connection);
            var now = api.Registration.Clock.GetUtcNow();
            var start = new DateTimeOffset(now.UtcDateTime.Date.AddDays(-7), TimeSpan.Zero);
            var saved = await SavedAsync(client, connection,
                [.. Enumerable.Range(0, 672).Select(i => Steps(start.AddMinutes(15 * i), 1 + i, i, i))],
                [.. Enumerable.Range(0, 2_016).Select(i => Rate(start.AddMinutes(5 * i), 60 + (i % 90)))]);
            Assert.Equal(2_688, saved["saved"]!.GetValue<int>());
        }
    }

    [Fact]
    public async Task NothingIsSavedOnceTheBandIsGoneAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            foreach (var end in new Func<Task<HttpResponseMessage>>[]
            {
                () => DisconnectAsync(client), () => PermitAsync(client, Collection, given: false),
                () => DeleteAsync(client)
            })
            {
                var (connection, midnight) = await WornAsync(api, client);
                await DoneAsync(end());
                using var late = await SaveAsync(client, connection, [Steps(midnight, 10)]);
                await DiscoveryProfileApi.AssertProblemAsync(late, HttpStatusCode.Conflict, "band_not_connected");
                Assert.DoesNotContain("band_steps", await TablesAsync(userId), StringComparison.Ordinal);
            }

            // What the band recorded while it was not allowed to is not taken in later.
            var again = await ConnectedAsync(client);
            var before = api.Registration.Clock.GetUtcNow().AddHours(-1);
            Assert.Equal(0, (await SavedAsync(client, again, null, [Rate(before, 70)]))["saved"]!.GetValue<int>());
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => SaveAsync(client, Guid.NewGuid()));
        await AssertNotEligibleAsync(api, client => SaveAsync(client, Guid.NewGuid()));

        var (asha, _, ashaId) = await AccountNamesApi.SignedInAsync(api, Scope);
        var (bikash, _, _) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (asha)
        using (bikash)
        {
            var (connection, midnight) = await WornAsync(api, asha);
            var (other, _) = await WornAsync(api, bikash);
            foreach (var wrong in new[] { other, Guid.NewGuid() })
            {
                using var refused = await SaveAsync(asha, wrong, [Steps(midnight, 10)]);
                await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.Conflict, "band_not_connected");
            }

            JsonObject Changed(JsonObject item, string name, JsonNode? value)
            {
                item[name] = value;
                return item;
            }

            foreach (var (call, field) in new[]
            {
                (SaveAsync(asha, null), "connectionId"), (SaveAsync(asha, Guid.Empty), "connectionId"),
                (SaveAsync(asha, connection, [null]), "steps"),
                (SaveAsync(asha, connection, [Changed(Steps(midnight, 1), "steps", null)]), "steps"),
                (SaveAsync(asha, connection, [Changed(Steps(midnight, 1), "startsAt", "2026-12-28T06:15:00")]), "steps"),
                (SaveAsync(asha, connection, null, [Changed(Rate(midnight, 70), "measuredAt", "today")]), "heartRates"),
                (SaveAsync(asha, connection, null, [Changed(Rate(midnight, 70), "beatsPerMinute", null)]), "heartRates"),
                (SaveAsync(asha, connection, null,
                    [.. Enumerable.Range(0, 2_501).Select(i => Rate(midnight.AddMinutes(i), 70))]), "heartRates")
            })
            {
                using var refused = await call;
                var problem = await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.BadRequest,
                    "invalid_input");
                Assert.Equal(field, problem["field"]!.GetValue<string>());
            }

            Assert.Equal("band_connections band_permissions", await TablesAsync(ashaId));
        }
    }
}
