using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Reads every GET route of Discovery as one person, to find where something appears. The routes come from the contract, so
/// a new list or page is part of these checks without anybody thinking of it.
/// </summary>
/// <param name="people">The API of the test.</param>
/// <param name="q">A word that only the records of the test have.</param>
/// <param name="area">The area of the records of the test.</param>
internal sealed class EveryScreen(ConnectionsApi people, string q, string area)
{
    /// <summary>A word that no other record has. It is made of letters, as digits could look like a phone number.</summary>
    public static string NewWord() =>
        "Q" + string.Concat(Guid.NewGuid().ToString("N").Take(14).Select(digit => (char)(digit > '9' ? digit : digit + 55)));

    /// <summary>The records that the pages by identifier are opened with, by the name in the route.</summary>
    public Dictionary<string, Guid> Ids { get; } = [];

    /// <summary>
    /// The routes on which one of the texts appears. Lists are narrowed to the records of the test, because all tests share
    /// one database. They are read on a server of their own, because opening every screen twice is more than one person may
    /// ask of a server in a minute.
    /// </summary>
    public async Task<string[]> ShowingAsync(HttpClient person, params object[] sought)
    {
        await using var server = DiscoveryApi.People();
        var clock = server.Api.Registration.Clock;
        clock.Advance(people.Api.Registration.Clock.GetUtcNow() - clock.GetUtcNow());
        using var client = server.Api.Registration.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization = person.DefaultRequestHeaders.Authorization;
        var showing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (operation, route, parameters) in await RoutesAsync())
        {
            foreach (var address in Addresses(route, parameters))
            {
                using var response = await DiscoveryProfileApi.GetAsync(client, address);
                Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound
                    or HttpStatusCode.Forbidden or HttpStatusCode.Conflict, $"{address} answered {response.StatusCode}.");
                var text = await response.Content.ReadAsStringAsync();
                if (sought.Any(part => text.Contains(part.ToString()!, StringComparison.OrdinalIgnoreCase)))
                {
                    showing.Add(operation);
                }
            }
        }

        return [.. showing];
    }

    private static async Task<IReadOnlyList<(string Operation, string Route, string[] Parameters)>> RoutesAsync()
    {
        string[] elsewhere = ["account", "band", "media", "registration", "sessions", "staff", "users"];
        var contract = JsonNode.Parse(
            await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "openapi.json")))!;
        return [.. from path in contract["paths"]!.AsObject()
                   where path.Key.StartsWith("/api/v1/", StringComparison.Ordinal)
                       && !elsewhere.Contains(path.Key.Split('/')[3]) && path.Value!["get"] is not null
                   let read = path.Value!["get"]!
                   select (read["operationId"]!.GetValue<string>(), path.Key,
                       (read["parameters"]?.AsArray() ?? [])
                           .Where(parameter => parameter!["in"]!.GetValue<string>() == "query")
                           .Select(parameter => parameter!["name"]!.GetValue<string>()).ToArray())];
    }

    private IEnumerable<string> Addresses(string route, string[] parameters)
    {
        // The two kinds of a route that ends in a type or a state are read one by one.
        var parts = route.Split('/');
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].StartsWith('{'))
            {
                // A route with an identifier that the test does not know must be added to it.
                parts[i] = Ids.TryGetValue(parts[i].Trim('{', '}'), out var id)
                    ? id.ToString()
                    : throw new InvalidOperationException($"No record to open {route} with.");
            }
        }

        var address = string.Join('/', parts);
        var narrowed = new List<string>();
        narrowed.AddRange(parameters.Contains("q") ? [$"q={q}"] : []);
        narrowed.AddRange(parameters.Contains("query") ? [$"query={q}"] : []);
        narrowed.AddRange(parameters.Contains("area") ? [$"area={area}"] : []);
        narrowed.AddRange(parameters.Contains("limit") ? ["limit=50"] : []);
        string[] choices = parameters switch
        {
            _ when parameters.Contains("direction") => ["direction=received", "direction=sent"],
            // The saved list needs no type, and My Discovery needs one and knows applications.
            _ when parameters.Contains("type") && route.EndsWith("/saved", StringComparison.Ordinal) =>
                ["", .. Enum.GetValues<SavedItemType>().Select(type => "type=" + SavedItemRules.Code(type))],
            _ when parameters.Contains("type") =>
                ["type=activity", "type=event", "type=community", "type=opportunity", "type=application",
                    "type=activity&when=past", "type=event&when=past", "type=opportunity&when=past"],
            _ when parameters.Contains("status") => ["status=accepted", "status=pending"],
            _ => [""]
        };
        return choices.Select(choice =>
            $"{address}?{string.Join('&', narrowed.Append(choice).Where(part => part.Length > 0))}");
    }
}
