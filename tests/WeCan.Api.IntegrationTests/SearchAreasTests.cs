using System.Net;
using System.Text.Json.Nodes;
using WeCan.Api.Common;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SearchAreas: the cities and municipalities of Nepal by English or Nepali name, or by district.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SearchAreasTests
{
    private static Task<HttpResponseMessage> SearchAsync(HttpClient client, string query) =>
        GetAsync(client, $"/api/v1/discovery/areas?query={Uri.EscapeDataString(query)}");

    private static async Task<JsonArray> FoundAsync(HttpClient client, string query)
    {
        using var response = await SearchAsync(client, query);
        return (await OkAsync(response))["items"]!.AsArray();
    }

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            foreach (var query in new[] { "Pokhara", "pokh", "  POKHARA ", "पोखरा", "पोख" })
            {
                var first = (await FoundAsync(client, query))[0]!;
                Assert.Equal("np-kaski-pokhara", first["code"]!.GetValue<string>());
            }

            // Common Nepali spellings, spaces and dashes find the same place.
            foreach (var query in new[] { "काठमाडौं", "काठमाडौँ" })
            {
                Assert.Equal("np-kathmandu-kathmandu", (await FoundAsync(client, query))[0]!["code"]!.GetValue<string>());
            }

            Assert.Equal("Kageshwari-Manohara",
                (await FoundAsync(client, "kageshwari manohara"))[0]!["name"]!.GetValue<string>());

            // A district lists its cities and municipalities, the largest first.
            var kaski = await FoundAsync(client, "kaski");
            Assert.Equal(5, kaski.Count);
            Assert.Equal("Pokhara", kaski[0]!["name"]!.GetValue<string>());

            // Areas that share a name are told apart by district.
            var madi = (await FoundAsync(client, "madi")).Where(item => item!["name"]!.GetValue<string>() == "Madi")
                .Select(item => item!["district"]!.GetValue<string>()).ToArray();
            Assert.True(madi.Length > 1);
            Assert.Distinct(madi);

            Assert.Equal(20, (await FoundAsync(client, "ma")).Count);
            Assert.Empty(await FoundAsync(client, "Atlantis"));
            // Pattern characters are ordinary text.
            Assert.Empty(await FoundAsync(client, "po%ra"));
            Assert.Empty(await FoundAsync(client, "po_hara"));
            Assert.Empty(await FoundAsync(client, "x' OR 'a'='a"));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => SearchAsync(client, "pokhara"));

        var (client, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            foreach (var query in new[] { "", " ", "p", "--", "12", "po\0", new string('a', 51) })
            {
                using var refused = await SearchAsync(client, query);
                await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_input");
            }
        }
    }

    [Fact]
    public async Task OneAccountCannotFloodDiscoveryAsync()
    {
        await using var api = new SignInApi();
        var (client, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        var (other, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        using (other)
        {
            // Two full windows and one more request always cross the limit, even when a window ends in between.
            HttpResponseMessage? limited = null;
            for (var i = 0; i <= 2 * RateLimits.DiscoveryPerAccountPerMinute && limited is null; i++)
            {
                var response = await SearchAsync(client, "p");
                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    limited = response;
                }
                else
                {
                    response.Dispose();
                }
            }

            Assert.NotNull(limited);
            Assert.True(limited.Headers.Contains("Retry-After"));
            await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
            limited.Dispose();

            // The limit is per account, not per address.
            using var unaffected = await SearchAsync(other, "pokhara");
            Assert.Equal(HttpStatusCode.OK, unaffected.StatusCode);
        }
    }
}
