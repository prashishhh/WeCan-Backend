using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that manage the caller's fitness band.</summary>
internal static class BandApi
{
    public const string Route = "/api/v1/band";
    public const string Connection = Route + "/connection";
    public const string Scope = "band:use offline_access";
    public const string HealthData = "health_data";
    public const string Collection = "band_collection";

    public static Task<HttpResponseMessage> ReadAsync(HttpClient client) => client.GetAsync(Address(Route));

    /// <summary>The answer of GetBand, which must be a success.</summary>
    public static async Task<JsonObject> BandAsync(HttpClient client)
    {
        using var response = await ReadAsync(client);
        return await AccountNamesApi.OkAsync(response);
    }

    public static Task<HttpResponseMessage> PermitAsync(HttpClient client, string type, bool? given,
        Guid? documentId = null) => client.PutAsJsonAsync(Address($"{Route}/permissions/{type}"), new { given, documentId });

    public static Task<HttpResponseMessage> ConnectAsync(HttpClient client, Guid? connectionId, string? model = "hk50",
        string? firmwareVersion = "HK50_1.00.01") =>
        client.PutAsJsonAsync(Address(Connection), new { connectionId, model, firmwareVersion });

    public static Task<HttpResponseMessage> DisconnectAsync(HttpClient client) => client.DeleteAsync(Address(Connection));

    public static Task<HttpResponseMessage> DeleteAsync(HttpClient client) => client.DeleteAsync(Address(Route));

    /// <summary>Sends readings, each kind as the items of a JSON array.</summary>
    public static Task<HttpResponseMessage> SaveAsync(HttpClient client, Guid? connectionId, JsonArray? steps = null,
        JsonArray? heartRates = null) => client.PostAsJsonAsync(Address(Route + "/readings"),
            new JsonObject { ["connectionId"] = connectionId, ["steps"] = steps, ["heartRates"] = heartRates });

    /// <summary>Sends readings that must be accepted, and returns the answer.</summary>
    public static async Task<JsonObject> SavedAsync(HttpClient client, Guid connectionId, JsonArray? steps = null,
        JsonArray? heartRates = null)
    {
        using var response = await SaveAsync(client, connectionId, steps, heartRates);
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>A slot of steps as the app sends it.</summary>
    public static JsonObject Steps(DateTimeOffset startsAt, int steps, int? distanceMeters = null,
        int? calories = null) => new()
        {
            ["startsAt"] = Time(startsAt),
            ["steps"] = steps,
            ["distanceMeters"] = distanceMeters,
            ["calories"] = calories
        };

    /// <summary>A heart rate as the app sends it.</summary>
    public static JsonObject Rate(DateTimeOffset measuredAt, int beatsPerMinute) =>
        new() { ["measuredAt"] = Time(measuredAt), ["beatsPerMinute"] = beatsPerMinute };

    public static Task<HttpResponseMessage> DayAsync(HttpClient client, string date, string? timeZone) =>
        client.GetAsync(Address($"{Route}/days/{date}" + (timeZone is null ? "" : $"?timeZone={timeZone}")));

    /// <summary>A day as the app shows it.</summary>
    public static async Task<JsonObject> ShownDayAsync(HttpClient client, DateOnly date,
        string timeZone = "Asia/Kathmandu")
    {
        using var response = await DayAsync(client, date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), timeZone);
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>
    /// Connects a band as if it was three days ago, and returns the pairing and the beginning of yesterday in Nepal.
    /// </summary>
    public static async Task<(Guid Connection, DateTimeOffset Midnight)> WornAsync(SignInApi api, HttpClient client)
    {
        var connection = await ConnectedAsync(client);
        // The clock cannot move instead, because the token of the client would expire.
        await StaffApi.OwnerScalarAsync<Guid>("""
            UPDATE wecan.band_connections SET connected_at = connected_at - interval '3 days'
            WHERE connection_id = $1 RETURNING connection_id
            """, connection);
        var yesterday = api.Registration.Clock.GetUtcNow().ToOffset(Nepal).AddDays(-1);
        return (connection, new DateTimeOffset(yesterday.Date, Nepal));
    }

    /// <summary>The offset of Nepal.</summary>
    public static readonly TimeSpan Nepal = new(5, 45, 0);

    private static string Time(DateTimeOffset time) =>
        time.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);

    /// <summary>One permission as GetBand shows it.</summary>
    public static JsonNode Permission(JsonObject band, string type) =>
        band["permissions"]!.AsArray().Single(item => item!["type"]!.GetValue<string>() == type)!;

    /// <summary>Accepts the document that GetBand shows for a permission, and returns the document.</summary>
    public static async Task<Guid> GiveAsync(HttpClient client, string type)
    {
        var document = Permission(await BandAsync(client), type)["document"]!["documentId"]!.GetValue<Guid>();
        await SafetyApi.DoneAsync(PermitAsync(client, type, given: true, document));
        return document;
    }

    /// <summary>Gives both permissions and connects a band, whose pairing is returned.</summary>
    public static async Task<Guid> ConnectedAsync(HttpClient client)
    {
        await GiveAsync(client, HealthData);
        await GiveAsync(client, Collection);
        var connection = Guid.NewGuid();
        await SafetyApi.DoneAsync(ConnectAsync(client, connection));
        return connection;
    }

    /// <summary>How often the consent history holds a decision about one permission.</summary>
    public static Task<long> ConsentsAsync(RegistrationApi api, Guid userId, string type, short action) =>
        api.CountAsync("""
            SELECT count(*) FROM wecan.user_consents c JOIN wecan.consent_documents d ON d.id = c.consent_document_id
            WHERE c.user_id = $1 AND d.document_type = $2 AND c.action = $3
            """, userId, type, action);

    /// <summary>The tables of the band that hold something about a person, in alphabetical order.</summary>
    public static Task<string> TablesAsync(Guid userId) => StaffApi.OwnerScalarAsync<string>("""
        SELECT coalesce(string_agg(table_name, ' ' ORDER BY table_name), '')
        FROM information_schema.tables
        WHERE table_schema = 'wecan' AND table_name LIKE 'band\_%'
          AND (xpath('/row/found/text()', query_to_xml(format(
                   'SELECT EXISTS (SELECT FROM wecan.%I t WHERE position(%L IN t::text) > 0) AS found',
                   table_name, $1), false, true, '')))[1]::text = 'true'
        """, userId.ToString());

    /// <summary>Every table of the band. A table that a later step adds is part of it without anybody thinking of it.</summary>
    public static Task<string> AllTablesAsync() => StaffApi.OwnerScalarAsync<string>("""
        SELECT string_agg(table_name, ' ' ORDER BY table_name) FROM information_schema.tables
        WHERE table_schema = 'wecan' AND table_type = 'BASE TABLE' AND table_name LIKE 'band\_%'
        """);

    /// <summary>
    /// Asserts that a route refuses a caller without a token or without the scope, and answers 404 while bands are off.
    /// </summary>
    public static async Task AssertClosedAsync(SignInApi api, Func<HttpClient, Task<HttpResponseMessage>> call)
    {
        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await call(anonymous);
        await SessionsApi.AssertUnauthenticatedAsync(unauthenticated);

        var (reader, _, _) = await AccountNamesApi.SignedInAsync(api, "discovery:use offline_access");
        using (reader)
        {
            using var unscoped = await call(reader);
            Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);
        }

        var (client, _, _) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            // Another server of the same database, on which bands are off and their role is not even configured.
            await using var root = TokenServerHost.Create(null, ("Band:Enabled", "false"),
                ("ConnectionStrings:WeCanBand", ""));
            await using var off = root.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                services.AddSingleton<TimeProvider>(api.Registration.Clock)));
            using var hidden = off.CreateClient();
            hidden.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;
            using var missing = await call(hidden);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }
    }

    /// <summary>Asserts that a route refuses an account that is not active, and one of a minor or without a birth date.</summary>
    public static async Task AssertNotEligibleAsync(SignInApi api, Func<HttpClient, Task<HttpResponseMessage>> call)
    {
        var (client, _, userId) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            foreach (var change in new[]
            {
                "UPDATE wecan.user_profiles SET date_of_birth = NULL WHERE user_id = $1",
                "UPDATE wecan.user_profiles SET date_of_birth = current_date - 6000 WHERE user_id = $1",
                "UPDATE wecan.users SET status = 2 WHERE id = $1"
            })
            {
                await api.Registration.ExecuteAsync(change, userId);
                using var refused = await call(client);
                await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.Forbidden,
                    "discovery_not_available");
                await api.Registration.ExecuteAsync(
                    "UPDATE wecan.user_profiles SET date_of_birth = '1990-05-17' WHERE user_id = $1", userId);
            }
        }
    }

    private static Uri Address(string route) => new(route, UriKind.Relative);
}
