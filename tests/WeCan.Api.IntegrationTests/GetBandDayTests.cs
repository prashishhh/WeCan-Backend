using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.BandApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetBandDay: a day begins and ends where the person is, and only the owner sees it.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetBandDayTests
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
            var (connection, midnight) = await WornAsync(api, asha);
            await ConnectedAsync(bikash);
            await SavedAsync(asha, connection,
                [Steps(midnight.AddMinutes(-15), 1), Steps(midnight, 20, 15, 1), Steps(midnight.AddHours(23.75), 300)],
                [Rate(midnight.AddMinutes(-1), 200), Rate(midnight, 60), Rate(midnight.AddHours(12), 101)]);
            var date = DateOnly.FromDateTime(midnight.Date);
            var day = await ShownDayAsync(asha, date);
            Assert.Equal("Asia/Kathmandu", day["timeZone"]!.GetValue<string>());
            Assert.Equal(320, day["steps"]!["total"]!.GetValue<int>());
            Assert.Equal([midnight, midnight.AddHours(23.75)],
                day["steps"]!["slots"]!.AsArray().Select(slot => slot!["startsAt"]!.GetValue<DateTimeOffset>()));
            Assert.Null(day["steps"]!["slots"]![1]!["distanceMeters"]);
            Assert.Equal((60, 101, 81), (day["heartRate"]!["lowest"]!.GetValue<int>(),
                day["heartRate"]!["highest"]!.GetValue<int>(), day["heartRate"]!["average"]!.GetValue<int>()));
            Assert.Equal(1, (await ShownDayAsync(asha, date.AddDays(-1)))["steps"]!["total"]!.GetValue<int>());

            // By the clock of UTC it is still the day before for five hours and three quarters.
            var utc = await ShownDayAsync(asha, date.AddDays(-1), "Etc/UTC");
            Assert.Equal(21, utc["steps"]!["total"]!.GetValue<int>());

            // Nobody else has a part in it, and it stays after the band is disconnected.
            var other = await ShownDayAsync(bikash, date);
            Assert.Equal(0, other["steps"]!["total"]!.GetValue<int>());
            Assert.Empty(other["steps"]!["slots"]!.AsArray());
            Assert.Null(other["heartRate"]);
            await DoneAsync(DisconnectAsync(asha));
            Assert.Equal(day.ToJsonString(), (await ShownDayAsync(asha, date)).ToJsonString());
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => DayAsync(client, "2026-12-28", "Asia/Kathmandu"));
        await AssertNotEligibleAsync(api, client => DayAsync(client, "2026-12-28", "Asia/Kathmandu"));

        var (client, _, _) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            foreach (var (date, timeZone, field) in new[]
            {
                ("28-12-2026", "Asia/Kathmandu", "date"), ("2026-02-30", "Asia/Kathmandu", "date"),
                ("9999-12-31", "Asia/Kathmandu", "date"), ("2026-12-28", null, "timeZone"),
                ("2026-12-28", "Nepal", "timeZone")
            })
            {
                using var refused = await DayAsync(client, date, timeZone);
                var problem = await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.BadRequest,
                    "invalid_input");
                Assert.Equal(field, problem["field"]!.GetValue<string>());
            }
        }
    }
}
