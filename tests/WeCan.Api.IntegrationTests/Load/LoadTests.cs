using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using Npgsql;
using Xunit;
using Xunit.Abstractions;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests.Load;

/// <summary>
/// Measures the reads of Discovery on a database with 20,000 people. The target is 95 of 100 answers within 500 ms
/// (DISCOVERY_DESIGN.md section 8). It runs only when it is asked for, see LAUNCH_CHECKS.md.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class LoadTests(ITestOutputHelper output)
{
    private const int Servers = 4;
    private const int PeoplePerServer = 10;
    private const double TargetMilliseconds = 500;
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(60);

    /// <summary>One request for each person at this pace stays below the limit of 120 a minute.</summary>
    private static readonly TimeSpan Pace = TimeSpan.FromMilliseconds(550);

    [LoadFact]
    public async Task NineteenOfTwentyAnswersAreFastAsync()
    {
        var servers = Enumerable.Range(0, Servers).Select(_ => DiscoveryApi.People()).ToArray();
        try
        {
            var areas = await StaffApi.OwnerScalarAsync<string[]>(
                "SELECT ARRAY(SELECT code FROM wecan.areas WHERE kind > 2 ORDER BY code LIMIT 10)");
            var members = new List<Member>();
            foreach (var server in servers)
            {
                for (var i = 0; i < PeoplePerServer; i++)
                {
                    members.Add(await PeopleApi.PersonAsync(server, ("areaCode", areas[i])));
                }
            }

            await LoadDataAsync(servers[0].Api.Registration.Clock.GetUtcNow());

            // Every address is opened once first, so that the test measures no compilation.
            var addresses = new List<string[]>();
            for (var i = 0; i < members.Count; i++)
            {
                addresses.Add(await AddressesAsync(members[i], areas[i % PeoplePerServer]));
            }

            var times = new ConcurrentBag<(string Kind, double Milliseconds)>();
            foreach (var (member, own) in members.Zip(addresses))
            {
                if (member == members[0] || member == members[^1])
                {
                    foreach (var address in own)
                    {
                        await MeasureAsync(member, address, []);
                    }
                }
            }

            await Task.Delay(TimeSpan.FromMinutes(1));
            var watch = Stopwatch.StartNew();
            await Task.WhenAll(members.Select((member, index) => BrowseAsync(member, addresses[index], index)));
            Report(times, watch.Elapsed);

            async Task BrowseAsync(Member member, string[] own, int index)
            {
                await Task.Delay(Pace * index / members.Count);
                using var timer = new PeriodicTimer(Pace);
                for (var step = index; watch.Elapsed < Duration; step++)
                {
                    await MeasureAsync(member, own[step % own.Length], times);
                    await timer.WaitForNextTickAsync();
                }
            }
        }
        finally
        {
            foreach (var server in servers)
            {
                await server.DisposeAsync();
            }
        }
    }

    private static async Task LoadDataAsync(DateTimeOffset moment)
    {
        var data = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Load", "load-data.sql"));
        await using var owner = NpgsqlDataSource.Create(Environment.GetEnvironmentVariable("WECAN_TEST_OWNER")!);
        await using var command = owner.CreateCommand(data.Replace("{moment}",
            $"timestamptz '{moment.ToString("O", CultureInfo.InvariantCulture)}'", StringComparison.Ordinal));
        command.CommandTimeout = 300;
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>What a person opens while they look around, with real identifiers from their own lists.</summary>
    private static async Task<string[]> AddressesAsync(Member member, string area)
    {
        var person = await StaffApi.OwnerScalarAsync<Guid>("""
            SELECT id FROM wecan.users WHERE username LIKE 'load.person.%' ORDER BY md5(id::text || $1) LIMIT 1
            """, member.Id.ToString());
        var activity = await StaffApi.OwnerScalarAsync<Guid>("SELECT id FROM wecan.activities WHERE state = 2 LIMIT 1");
        var gathering = await StaffApi.OwnerScalarAsync<Guid>("SELECT id FROM wecan.events WHERE state = 3 LIMIT 1");
        var community = await StaffApi.OwnerScalarAsync<Guid>(
            "SELECT id FROM wecan.communities WHERE state = 3 AND visibility = 1 LIMIT 1");
        var listing = await StaffApi.OwnerScalarAsync<Guid>("SELECT id FROM wecan.opportunities WHERE state = 3 LIMIT 1");
        var place = await StaffApi.OwnerScalarAsync<Guid>("SELECT id FROM wecan.places WHERE state = 2 LIMIT 1");
        var chat = await StaffApi.OwnerScalarAsync<Guid>(
            "SELECT conversation_id FROM wecan.conversation_members WHERE user_id = $1 LIMIT 1", member.Id);
        return
        [
            "/discovery/home", "/people", $"/people?area={area}", $"/people/{person}", "/now/sessions",
            $"/activities?area={area}", "/activities", $"/activities/{activity}",
            $"/events?area={area}", $"/events/{gathering}",
            "/communities", $"/communities?area={area}", $"/communities/{community}", $"/communities/{community}/posts",
            $"/places?area={area}", $"/places/{place}",
            "/opportunities", $"/opportunities?area={area}", $"/opportunities/{listing}",
            "/discovery/search?q=walk", $"/discovery/search?q=tea&area={area}", "/discovery/search?q=nothing%20fits",
            "/activities?q=river%201", "/places?q=cafe",
            "/discovery/mine?type=activity", "/discovery/mine?type=application", "/saved", "/notifications",
            "/connections", "/conversations", $"/conversations/{chat}/messages"
        ];
    }

    private static async Task MeasureAsync(Member member, string address,
        ConcurrentBag<(string Kind, double Milliseconds)> times)
    {
        var start = Stopwatch.GetTimestamp();
        using var response = await member.Client.GetAsync(new Uri("/api/v1" + address, UriKind.Relative));
        await response.Content.ReadAsByteArrayAsync();
        times.Add((Kind(address), Stopwatch.GetElapsedTime(start).TotalMilliseconds));
        Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound,
            $"{address} answered {response.StatusCode}.");
    }

    /// <summary>The address without its identifiers and values, to put the same reads together.</summary>
    private static string Kind(string address) => string.Join('/', address.Split('?')[0].Split('/')
        .Select(part => Guid.TryParse(part, out _) ? "{id}" : part)) + (address.Contains('?', StringComparison.Ordinal)
            ? "?" + string.Join('&', address.Split('?')[1].Split('&').Select(part => part.Split('=')[0]))
            : "");

    private void Report(IReadOnlyCollection<(string Kind, double Milliseconds)> times, TimeSpan elapsed)
    {
        var all = times.Select(time => time.Milliseconds).Order().ToArray();
        output.WriteLine($"{all.Length} requests, {all.Length / elapsed.TotalSeconds:F0} a second");
        Line("all", all);
        foreach (var kind in times.GroupBy(time => time.Kind).OrderByDescending(kind => kind.Max(time => time.Milliseconds)))
        {
            Line(kind.Key, [.. kind.Select(time => time.Milliseconds).Order()]);
        }

        Assert.All(times.GroupBy(time => time.Kind), kind =>
            Assert.True(At([.. kind.Select(time => time.Milliseconds).Order()], 0.95) < TargetMilliseconds, kind.Key));

        void Line(string name, double[] sorted) => output.WriteLine(
            $"{name,-40} half {At(sorted, 0.5),6:F0} ms   95% {At(sorted, 0.95),6:F0} ms   slowest {sorted[^1],6:F0} ms");
    }

    private static double At(double[] sorted, double part) => sorted[(int)Math.Ceiling(sorted.Length * part) - 1];
}
