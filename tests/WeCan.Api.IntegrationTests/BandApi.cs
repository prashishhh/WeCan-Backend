using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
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
            await using var off = TokenServerHost.Create(null, ("Band:Enabled", "false"),
                ("ConnectionStrings:WeCanBand", ""));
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
