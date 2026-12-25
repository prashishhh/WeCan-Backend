using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that plan events, register for them and write updates.</summary>
/// <remarks>All tests share one database, so each test that lists events uses an area of its own.</remarks>
internal static class EventsApi
{
    public const string Events = "/api/v1/events";
    public const string Link = "https://meet.example.com/walk";

    /// <summary>The API with Events and Communities switched on.</summary>
    public static ConnectionsApi People()
    {
        var people = CommunitiesApi.People();
        people.Switches.On.Add(DiscoveryFeature.Events);
        return people;
    }

    /// <summary>A valid public plan in two days, at a venue and online, with any part of it replaced.</summary>
    public static JsonObject Plan(ConnectionsApi people, params (string Name, JsonNode? Value)[] changes)
    {
        var start = people.Api.Registration.Clock.GetUtcNow().AddDays(2);
        var plan = new JsonObject
        {
            ["title"] = "Lake clean-up",
            ["description"] = "Two hours of work, then tea for everybody.",
            ["category"] = "coffee-and-tea",
            ["areaCode"] = "np-kaski-pokhara",
            ["startsAt"] = start,
            ["endsAt"] = start.AddHours(3),
            ["timeZone"] = "Asia/Kathmandu",
            ["capacity"] = 10,
            ["visibility"] = "public",
            ["venue"] = "The boat house",
            ["onlineLink"] = Link
        };
        foreach (var (name, value) in changes)
        {
            plan[name] = value;
        }

        return plan;
    }

    public static Task<HttpResponseMessage> CreateAsync(HttpClient client, JsonObject plan) =>
        client.PostAsJsonAsync(new Uri(Events, UriKind.Relative), plan);

    /// <summary>Saves a draft, which must be accepted, and returns its identifier.</summary>
    public static async Task<Guid> DraftedAsync(ConnectionsApi people, HttpClient client,
        params (string Name, JsonNode? Value)[] changes)
    {
        using var response = await CreateAsync(client, Plan(people, changes));
        Assert.True(response.StatusCode == HttpStatusCode.Created,
            $"The draft answered {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await RegistrationApi.ReadObjectAsync(response))["eventId"]!.GetValue<Guid>();
    }

    /// <summary>Publishes a draft and returns the status this led to.</summary>
    public static async Task<string> PublishAsync(HttpClient client, Guid id)
    {
        using var response = await ActAsync(client, id, "publish");
        return (await AccountNamesApi.OkAsync(response))["status"]!.GetValue<string>();
    }

    /// <summary>Saves and publishes an event. When it has to wait for staff, they approve it.</summary>
    public static async Task<Guid> PublishedAsync(ConnectionsApi people, HttpClient client,
        params (string Name, JsonNode? Value)[] changes)
    {
        var id = await DraftedAsync(people, client, changes);
        if (await PublishAsync(client, id) is "waiting_for_check")
        {
            Assert.True(await DecideAsync(people, id, approve: true));
        }

        return id;
    }

    /// <summary>The check that waits for an event.</summary>
    public static Task<Guid> CheckOfAsync(Guid id) => CommunitiesApi.CheckOfAsync(id);

    /// <summary>Decides about a waiting event as staff do. Returns whether the decision counted.</summary>
    public static async Task<bool> DecideAsync(ConnectionsApi people, Guid id, bool approve) =>
        await StaffApi.OwnerScalarAsync<bool>("SELECT wecan.decide_check($1, $2, $3, NULL, $4)", await CheckOfAsync(id),
            approve, approve ? DBNull.Value : "Say where it is.", people.Api.Registration.Clock.GetUtcNow());

    public static Task<HttpResponseMessage> UpdateAsync(HttpClient client, Guid id, JsonObject plan) =>
        client.PutAsJsonAsync(new Uri($"{Events}/{id}", UriKind.Relative), plan);

    /// <summary>Changes an event, which must be accepted, and returns whether a part of it waits for staff.</summary>
    public static async Task<bool> ChangedAsync(HttpClient client, Guid id, JsonObject plan)
    {
        using var response = await UpdateAsync(client, id, plan);
        return (await AccountNamesApi.OkAsync(response))["changeWaits"]!.GetValue<bool>();
    }

    /// <summary>Publishes or cancels an event.</summary>
    public static Task<HttpResponseMessage> ActAsync(HttpClient client, Guid id, string action) =>
        client.PostAsync(new Uri($"{Events}/{id}/{action}", UriKind.Relative), content: null);

    public static Task<HttpResponseMessage> RegisterAsync(HttpClient client, Guid id) =>
        client.PutAsync(new Uri($"{Events}/{id}/registration", UriKind.Relative), content: null);

    public static Task<HttpResponseMessage> UnregisterAsync(HttpClient client, Guid id) =>
        client.DeleteAsync(new Uri($"{Events}/{id}/registration", UriKind.Relative));

    public static Task<HttpResponseMessage> RemoveAsync(HttpClient client, Guid id, Guid userId) =>
        client.DeleteAsync(new Uri($"{Events}/{id}/registrations/{userId}", UriKind.Relative));

    public static Task<HttpResponseMessage> RegistrationsAsync(HttpClient client, Guid id, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, $"{Events}/{id}/registrations{query}");

    /// <summary>Who has a seat, the newest first.</summary>
    public static async Task<Guid[]> RegisteredAsync(HttpClient client, Guid id, string query = "") =>
        [.. (await ItemsAsync(RegistrationsAsync(client, id, query))).Select(item => item!["userId"]!.GetValue<Guid>())];

    public static Task<HttpResponseMessage> AnnounceAsync(HttpClient client, Guid id, string text = "Bring gloves.",
        Guid? clientUpdateId = null) => client.PostAsJsonAsync(new Uri($"{Events}/{id}/updates", UriKind.Relative),
            new { clientUpdateId = clientUpdateId ?? Guid.NewGuid(), text });

    /// <summary>Sends an update, which must be accepted, and returns its identifier.</summary>
    public static async Task<Guid> AnnouncedAsync(HttpClient client, Guid id, string text = "Bring gloves.",
        Guid? clientUpdateId = null)
    {
        using var response = await AnnounceAsync(client, id, text, clientUpdateId);
        Assert.True(response.StatusCode == HttpStatusCode.Created,
            $"The update answered {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await RegistrationApi.ReadObjectAsync(response))["updateId"]!.GetValue<Guid>();
    }

    public static Task<HttpResponseMessage> UpdatesAsync(HttpClient client, Guid id, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, $"{Events}/{id}/updates{query}");

    /// <summary>The texts of the updates, the newest first.</summary>
    public static async Task<string[]> TextsAsync(HttpClient client, Guid id, string query = "") =>
        [.. (await ItemsAsync(UpdatesAsync(client, id, query))).Select(item => item!["text"]!.GetValue<string>())];

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid id) =>
        DiscoveryProfileApi.GetAsync(client, $"{Events}/{id}");

    /// <summary>An event that the person can open.</summary>
    public static async Task<JsonObject> OpenedAsync(HttpClient client, Guid id)
    {
        using var response = await GetAsync(client, id);
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>One value of the card of an event.</summary>
    public static async Task<string?> CardAsync(HttpClient client, Guid id, string name) =>
        (await OpenedAsync(client, id))["card"]![name]?.ToString();

    public static Task<HttpResponseMessage> BrowseAsync(HttpClient client, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, Events + query);

    /// <summary>The events a person finds.</summary>
    public static async Task<Guid[]> SeenAsync(HttpClient client, string query = "") =>
        [.. (await ItemsAsync(BrowseAsync(client, query))).Select(item => item!["eventId"]!.GetValue<Guid>())];

    /// <summary>Asserts that a call finds nothing.</summary>
    public static Task NotFoundAsync(Task<HttpResponseMessage> call) =>
        RefusedAsync(call, HttpStatusCode.NotFound, "not_found");

    /// <summary>Asserts that the state of an event does not allow a call.</summary>
    public static Task ConflictAsync(Task<HttpResponseMessage> call, string code) =>
        RefusedAsync(call, HttpStatusCode.Conflict, code);

    /// <summary>
    /// Asserts what every operation refuses: a caller who is signed out, without the scope or without a birth date, and
    /// everyone while Events is switched off.
    /// </summary>
    public static async Task AssertGuardedAsync(ConnectionsApi people, Func<HttpClient, Task<HttpResponseMessage>> call)
    {
        await DiscoveryProfileApi.AssertClosedAsync(people.Api, call, ChatApi.ChatScope);
        using var asha = await people.HiddenAsync();
        people.Switches.On.Remove(DiscoveryFeature.Events);
        await NotFoundAsync(call(asha.Client));
        people.Switches.On.Add(DiscoveryFeature.Events);
    }

    /// <summary>The types of a person's notifications about one event, the newest first.</summary>
    public static Task<string[]> ToldAsync(ConnectionsApi people, HttpClient client, Guid id) =>
        ActivitiesApi.ToldAsync(people, client, id);

    public static Task<short> StateAsync(Guid id) =>
        StaffApi.OwnerScalarAsync<short>("SELECT state FROM wecan.events WHERE id = $1", id);
}
