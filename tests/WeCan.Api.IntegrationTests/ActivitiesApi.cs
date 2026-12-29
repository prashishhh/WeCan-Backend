using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Plans.KeepPlanTime;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that plan activities, join them and answer requests.</summary>
/// <remarks>All tests share one database, so each test that lists activities uses an area of its own.</remarks>
internal static class ActivitiesApi
{
    public const string Activities = "/api/v1/activities";

    /// <summary>The API with Activities switched on, and people who may also chat.</summary>
    public static ConnectionsApi People()
    {
        var people = ChatApi.People();
        people.Switches.On.Add(DiscoveryFeature.Activities);
        return people;
    }

    /// <summary>A valid plan for tomorrow that everyone may join, with any part of it replaced.</summary>
    public static JsonObject Plan(ConnectionsApi people, params (string Name, JsonNode? Value)[] changes)
    {
        var start = people.Api.Registration.Clock.GetUtcNow().AddDays(2);
        var plan = new JsonObject
        {
            ["title"] = "Morning walk",
            ["description"] = "An easy walk for everybody.",
            ["category"] = "coffee-and-tea",
            ["areaCode"] = "np-kaski-pokhara",
            ["startsAt"] = start,
            ["endsAt"] = start.AddHours(3),
            ["timeZone"] = "Asia/Kathmandu",
            ["capacity"] = 10,
            ["joining"] = "open",
            ["visibility"] = "public",
            ["meetingPlace"] = "The north gate"
        };
        foreach (var (name, value) in changes)
        {
            plan[name] = value;
        }

        return plan;
    }

    public static Task<HttpResponseMessage> CreateAsync(HttpClient client, JsonObject plan) =>
        client.PostAsJsonAsync(new Uri(Activities, UriKind.Relative), plan);

    /// <summary>Saves a draft, which must be accepted, and returns its identifier.</summary>
    public static async Task<Guid> DraftedAsync(ConnectionsApi people, HttpClient client,
        params (string Name, JsonNode? Value)[] changes)
    {
        using var response = await CreateAsync(client, Plan(people, changes));
        Assert.True(response.StatusCode == HttpStatusCode.Created,
            $"The draft answered {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await RegistrationApi.ReadObjectAsync(response))["activityId"]!.GetValue<Guid>();
    }

    /// <summary>Saves and publishes an activity.</summary>
    public static async Task<Guid> PublishedAsync(ConnectionsApi people, HttpClient client,
        params (string Name, JsonNode? Value)[] changes)
    {
        var id = await DraftedAsync(people, client, changes);
        await SafetyApi.DoneAsync(ActAsync(client, id, "publish"));
        return id;
    }

    public static Task<HttpResponseMessage> UpdateAsync(HttpClient client, Guid id, JsonObject plan) =>
        client.PutAsJsonAsync(new Uri($"{Activities}/{id}", UriKind.Relative), plan);

    /// <summary>Publishes, cancels, joins or leaves an activity.</summary>
    public static Task<HttpResponseMessage> ActAsync(HttpClient client, Guid id, string action) =>
        client.PostAsync(new Uri($"{Activities}/{id}/{action}", UriKind.Relative), content: null);

    /// <summary>Joins an activity and returns the status this led to.</summary>
    public static async Task<string> JoinedAsync(HttpClient client, Guid id)
    {
        using var response = await ActAsync(client, id, "join");
        return (await AccountNamesApi.OkAsync(response))["status"]!.GetValue<string>();
    }

    public static Task<HttpResponseMessage> InviteAsync(HttpClient client, Guid id, Guid userId) =>
        client.PostAsJsonAsync(new Uri($"{Activities}/{id}/invitations", UriKind.Relative), new { userId });

    /// <summary>Accepts, declines or removes a person.</summary>
    public static Task<HttpResponseMessage> DecideAsync(HttpClient client, Guid id, Guid userId, string decision) =>
        client.PostAsync(new Uri($"{Activities}/{id}/members/{userId}/{decision}", UriKind.Relative), content: null);

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid id) =>
        DiscoveryProfileApi.GetAsync(client, $"{Activities}/{id}");

    /// <summary>An activity that the person can open.</summary>
    public static async Task<JsonObject> OpenedAsync(HttpClient client, Guid id)
    {
        using var response = await GetAsync(client, id);
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>The group chat of an activity, as a person in it finds it.</summary>
    public static async Task<Guid> ChatOfAsync(HttpClient client, Guid id) =>
        (await OpenedAsync(client, id))["conversationId"]!.GetValue<Guid>();

    public static Task<HttpResponseMessage> BrowseAsync(HttpClient client, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, Activities + query);

    /// <summary>The activities a person finds.</summary>
    public static async Task<Guid[]> SeenAsync(HttpClient client, string query = "") =>
        [.. (await ItemsAsync(BrowseAsync(client, query))).Select(item => item!["activityId"]!.GetValue<Guid>())];

    public static Task<HttpResponseMessage> MembersAsync(HttpClient client, Guid id, string query) =>
        DiscoveryProfileApi.GetAsync(client, $"{Activities}/{id}/members{query}");

    /// <summary>The people with one status.</summary>
    public static async Task<Guid[]> PeopleOfAsync(HttpClient client, Guid id, string status) =>
        [.. (await ItemsAsync(MembersAsync(client, id, "?status=" + status)))
            .Select(item => item!["person"]!["userId"]!.GetValue<Guid>())];

    /// <summary>Asserts that a call finds nothing.</summary>
    public static Task NotFoundAsync(Task<HttpResponseMessage> call) =>
        RefusedAsync(call, HttpStatusCode.NotFound, "not_found");

    /// <summary>Asserts that the state of an activity does not allow a call.</summary>
    public static Task ConflictAsync(Task<HttpResponseMessage> call, string code) =>
        RefusedAsync(call, HttpStatusCode.Conflict, code);

    /// <summary>
    /// Asserts what every operation refuses: a caller who is signed out, without the scope or without a birth date, and
    /// everyone while Activities is switched off.
    /// </summary>
    public static async Task AssertGuardedAsync(ConnectionsApi people, Func<HttpClient, Task<HttpResponseMessage>> call)
    {
        await DiscoveryProfileApi.AssertClosedAsync(people.Api, call, ChatApi.ChatScope);
        using var asha = await people.HiddenAsync();
        people.Switches.On.Remove(DiscoveryFeature.Activities);
        await NotFoundAsync(call(asha.Client));
        people.Switches.On.Add(DiscoveryFeature.Activities);
    }

    /// <summary>Reminds of plans and completes them, as the background service does.</summary>
    public static async Task KeepTimeAsync(ConnectionsApi people)
    {
        await using var scope = people.Api.Registration.Host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<KeepPlanTimeHandler>().HandleAsync(CancellationToken.None);
    }

    /// <summary>The types of a person's notifications about one activity, the newest first.</summary>
    public static async Task<string[]> ToldAsync(ConnectionsApi people, HttpClient client, Guid id)
    {
        await people.DispatchAsync();
        return [.. (await ItemsAsync(NotificationsAsync(client)))
            .Where(item => item!["subjectId"]!.GetValue<Guid>() == id)
            .Select(item => item!["type"]!.GetValue<string>())];
    }

    /// <summary>What the only notification of one type about a plan says that changed, joined by commas.</summary>
    public static async Task<string?> ChangesAsync(ConnectionsApi people, HttpClient client, Guid id, string type)
    {
        await people.DispatchAsync();
        var told = Assert.Single(await ItemsAsync(NotificationsAsync(client)), item =>
            item!["subjectId"]!.GetValue<Guid>() == id && item["type"]!.GetValue<string>() == type)!;
        return told["changes"] is JsonArray changes
            ? string.Join(",", changes.Select(change => change!.GetValue<string>()))
            : null;
    }

    public static Task<short> StateAsync(ConnectionsApi people, Guid id) =>
        people.Api.Registration.ScalarAsync<short>("SELECT state FROM wecan.activities WHERE id = $1", id);

    public static Task<short> MemberStateAsync(ConnectionsApi people, Guid id, Guid userId) =>
        people.Api.Registration.ScalarAsync<short>(
            "SELECT state FROM wecan.activity_members WHERE activity_id = $1 AND user_id = $2", id, userId);
}
