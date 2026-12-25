using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Opportunities;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that write listings and find those of others.</summary>
/// <remarks>All tests share one database, so each test that reads the list uses an area of its own.</remarks>
internal static class OpportunitiesApi
{
    public const string Opportunities = "/api/v1/opportunities";

    /// <summary>The API with Opportunities and Communities switched on.</summary>
    public static ConnectionsApi People()
    {
        var people = CommunitiesApi.People();
        people.Switches.On.Add(DiscoveryFeature.Opportunities);
        return people;
    }

    /// <summary>A valid listing without a deadline, with any part of it replaced.</summary>
    public static JsonObject Listing(params (string Name, JsonNode? Value)[] changes)
    {
        var listing = new JsonObject
        {
            ["title"] = "Photographer wanted",
            ["description"] = "We make a small book about the old town and look for somebody with a camera.",
            ["category"] = "project-collaboration",
            ["workArrangement"] = "in_person",
            ["skills"] = new JsonArray("photography", "writing"),
            ["areaCode"] = "np-kaski-pokhara"
        };
        foreach (var (name, value) in changes)
        {
            listing[name] = value;
        }

        return listing;
    }

    public static Task<HttpResponseMessage> CreateAsync(HttpClient client, JsonObject listing) =>
        client.PostAsJsonAsync(new Uri(Opportunities, UriKind.Relative), listing);

    /// <summary>Saves a draft, which must be accepted, and returns its identifier.</summary>
    public static async Task<Guid> DraftedAsync(HttpClient client, params (string Name, JsonNode? Value)[] changes)
    {
        using var response = await CreateAsync(client, Listing(changes));
        Assert.True(response.StatusCode == HttpStatusCode.Created,
            $"The draft answered {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await RegistrationApi.ReadObjectAsync(response))["opportunityId"]!.GetValue<Guid>();
    }

    /// <summary>Sends a draft to staff and returns the status this led to.</summary>
    public static async Task<string> PublishAsync(HttpClient client, Guid id)
    {
        using var response = await ActAsync(client, id, "publish");
        return (await AccountNamesApi.OkAsync(response))["status"]!.GetValue<string>();
    }

    /// <summary>A listing that staff approved.</summary>
    public static async Task<Guid> PublishedAsync(ConnectionsApi people, HttpClient client,
        params (string Name, JsonNode? Value)[] changes)
    {
        var id = await DraftedAsync(client, changes);
        Assert.Equal("waiting_for_check", await PublishAsync(client, id));
        Assert.True(await DecideAsync(people, id, approve: true));
        return id;
    }

    /// <summary>Decides about a waiting listing as staff do. Returns whether the decision counted.</summary>
    public static async Task<bool> DecideAsync(ConnectionsApi people, Guid id, bool approve) =>
        await StaffApi.OwnerScalarAsync<bool>("SELECT wecan.decide_check($1, $2, $3, NULL, $4)",
            await CommunitiesApi.CheckOfAsync(id), approve, approve ? DBNull.Value : "Say what people will do.",
            people.Api.Registration.Clock.GetUtcNow());

    public static Task<HttpResponseMessage> UpdateAsync(HttpClient client, Guid id, JsonObject listing) =>
        client.PutAsJsonAsync(new Uri($"{Opportunities}/{id}", UriKind.Relative), listing);

    /// <summary>Changes a listing, which must be accepted, and returns the status this led to.</summary>
    public static async Task<string> UpdatedAsync(HttpClient client, Guid id,
        params (string Name, JsonNode? Value)[] changes)
    {
        using var response = await UpdateAsync(client, id, Listing(changes));
        return (await AccountNamesApi.OkAsync(response))["status"]!.GetValue<string>();
    }

    /// <summary>Changes a listing, which must be accepted, and returns whether a part of it waits for staff.</summary>
    public static async Task<bool> ChangedAsync(HttpClient client, Guid id,
        params (string Name, JsonNode? Value)[] changes)
    {
        using var response = await UpdateAsync(client, id, Listing(changes));
        return (await AccountNamesApi.OkAsync(response))["changeWaits"]!.GetValue<bool>();
    }

    /// <summary>Publishes or closes a listing.</summary>
    public static Task<HttpResponseMessage> ActAsync(HttpClient client, Guid id, string action) =>
        client.PostAsync(new Uri($"{Opportunities}/{id}/{action}", UriKind.Relative), content: null);

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid id) =>
        DiscoveryProfileApi.GetAsync(client, $"{Opportunities}/{id}");

    /// <summary>A listing that the person can open.</summary>
    public static async Task<JsonObject> OpenedAsync(HttpClient client, Guid id)
    {
        using var response = await GetAsync(client, id);
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>One value of the card of a listing.</summary>
    public static async Task<string?> CardAsync(HttpClient client, Guid id, string name) =>
        (await OpenedAsync(client, id))["card"]![name]?.ToString();

    public static Task<HttpResponseMessage> BrowseAsync(HttpClient client, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, Opportunities + query);

    /// <summary>The listings a person finds.</summary>
    public static async Task<Guid[]> SeenAsync(HttpClient client, string query = "") =>
        [.. (await ItemsAsync(BrowseAsync(client, query)))
            .Select(item => item!["opportunityId"]!.GetValue<Guid>())];

    /// <summary>Asserts that a call finds nothing.</summary>
    public static Task NotFoundAsync(Task<HttpResponseMessage> call) =>
        RefusedAsync(call, HttpStatusCode.NotFound, "not_found");

    /// <summary>Asserts that the state of a listing does not allow a call.</summary>
    public static Task ConflictAsync(Task<HttpResponseMessage> call, string code) =>
        RefusedAsync(call, HttpStatusCode.Conflict, code);

    /// <summary>
    /// Asserts what every operation refuses: a caller who is signed out, without the scope or without a birth date, and
    /// everyone while Opportunities is switched off.
    /// </summary>
    public static async Task AssertGuardedAsync(ConnectionsApi people, Func<HttpClient, Task<HttpResponseMessage>> call)
    {
        await DiscoveryProfileApi.AssertClosedAsync(people.Api, call, ChatApi.ChatScope);
        using var asha = await people.HiddenAsync();
        people.Switches.On.Remove(DiscoveryFeature.Opportunities);
        await NotFoundAsync(call(asha.Client));
        people.Switches.On.Add(DiscoveryFeature.Opportunities);
    }

    /// <summary>The types of a person's notifications about one listing, the newest first.</summary>
    public static Task<string[]> ToldAsync(ConnectionsApi people, HttpClient client, Guid id) =>
        ActivitiesApi.ToldAsync(people, client, id);

    public static Task<short> StateAsync(Guid id) =>
        StaffApi.OwnerScalarAsync<short>("SELECT state FROM wecan.opportunities WHERE id = $1", id);

    public static Task<HttpResponseMessage> ApplyAsync(HttpClient client, Guid id, string? introduction = "I have a camera") =>
        client.PostAsJsonAsync(new Uri($"{Opportunities}/{id}/applications", UriKind.Relative),
            new JsonObject { ["introduction"] = introduction });

    /// <summary>Applies, which must be accepted, and returns the application.</summary>
    public static async Task<Guid> AppliedAsync(HttpClient client, Guid id, string introduction = "I have a camera")
    {
        using var response = await ApplyAsync(client, id, introduction);
        var own = await AccountNamesApi.OkAsync(response);
        Assert.Equal("pending", own["status"]!.GetValue<string>());
        return own["applicationId"]!.GetValue<Guid>();
    }

    /// <summary>Accepts, declines or withdraws an application.</summary>
    public static Task<HttpResponseMessage> AnswerAsync(HttpClient client, Guid id, Guid application, string action) =>
        ActAsync(client, id, $"applications/{application}/{action}");

    /// <summary>Accepts an application and returns the chat this opened.</summary>
    public static async Task<Guid> AcceptedAsync(HttpClient client, Guid id, Guid application)
    {
        using var response = await AnswerAsync(client, id, application, "accept");
        return (await AccountNamesApi.OkAsync(response))["conversationId"]!.GetValue<Guid>();
    }

    public static Task<HttpResponseMessage> ApplicationsAsync(HttpClient client, Guid id, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, $"{Opportunities}/{id}/applications{query}");

    /// <summary>The applications that the publisher finds in one state.</summary>
    public static async Task<Guid[]> ReceivedAsync(HttpClient client, Guid id, string status = "pending") =>
        [.. (await ItemsAsync(ApplicationsAsync(client, id, $"?status={status}")))
            .Select(item => item!["applicationId"]!.GetValue<Guid>())];

    public static async Task<ApplicationState> ApplicationStateAsync(Guid application) =>
        (ApplicationState)await StaffApi.OwnerScalarAsync<short>(
            "SELECT state FROM wecan.opportunity_applications WHERE id = $1", application);
}
