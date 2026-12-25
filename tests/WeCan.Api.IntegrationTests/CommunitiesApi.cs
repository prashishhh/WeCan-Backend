using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that found communities, join them and manage their members.</summary>
/// <remarks>All tests share one database, so each test that lists communities uses an area of its own.</remarks>
internal static class CommunitiesApi
{
    public const string Communities = "/api/v1/communities";
    public const string Checks = "/api/v1/staff/checks";
    public const string Ownerless = "/api/v1/staff/communities";

    /// <summary>The API with Communities switched on.</summary>
    public static ConnectionsApi People()
    {
        var people = ChatApi.People();
        people.Switches.On.Add(DiscoveryFeature.Communities);
        return people;
    }

    /// <summary>A valid local community that everyone may join, with any part of it replaced.</summary>
    public static JsonObject Plan(params (string Name, JsonNode? Value)[] changes)
    {
        var plan = new JsonObject
        {
            ["name"] = "Lakeside walkers",
            ["description"] = "People who like to walk by the lake.",
            ["rules"] = "Be kind. Leave no waste.",
            ["category"] = "coffee-and-tea",
            ["scope"] = "local",
            ["areaCode"] = "np-kaski-pokhara",
            ["visibility"] = "public",
            ["joining"] = "open"
        };
        foreach (var (name, value) in changes)
        {
            plan[name] = value;
        }

        return plan;
    }

    public static Task<HttpResponseMessage> CreateAsync(HttpClient client, JsonObject plan) =>
        client.PostAsJsonAsync(new Uri(Communities, UriKind.Relative), plan);

    /// <summary>Saves a draft, which must be accepted, and returns its identifier.</summary>
    public static async Task<Guid> DraftedAsync(HttpClient client, params (string Name, JsonNode? Value)[] changes)
    {
        using var response = await CreateAsync(client, Plan(changes));
        Assert.True(response.StatusCode == HttpStatusCode.Created,
            $"The draft answered {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await RegistrationApi.ReadObjectAsync(response))["communityId"]!.GetValue<Guid>();
    }

    /// <summary>Saves a draft and sends it to staff. Returns the community and its check.</summary>
    public static async Task<(Guid Id, Guid Check)> SentToStaffAsync(HttpClient client,
        params (string Name, JsonNode? Value)[] changes)
    {
        var id = await DraftedAsync(client, changes);
        await SafetyApi.DoneAsync(ActAsync(client, id, "publish"));
        return (id, await CheckOfAsync(id));
    }

    /// <summary>The check that waits for a community.</summary>
    public static Task<Guid> CheckOfAsync(Guid id) => StaffApi.OwnerScalarAsync<Guid>(
        "SELECT id FROM wecan.content_checks WHERE target_id = $1 AND decided_at IS NULL", id);

    /// <summary>A community that staff opened.</summary>
    public static async Task<Guid> OpenedByStaffAsync(ConnectionsApi people, HttpClient client,
        params (string Name, JsonNode? Value)[] changes)
    {
        var (id, check) = await SentToStaffAsync(client, changes);
        Assert.True(await StaffApi.OwnerScalarAsync<bool>("SELECT wecan.decide_check($1, true, NULL, NULL, $2)", check,
            people.Api.Registration.Clock.GetUtcNow()));
        return id;
    }

    public static Task<HttpResponseMessage> UpdateAsync(HttpClient client, Guid id, JsonObject plan) =>
        client.PutAsJsonAsync(new Uri($"{Communities}/{id}", UriKind.Relative), plan);

    /// <summary>Changes a community, which must be accepted, and returns whether a part of it waits for staff.</summary>
    public static async Task<bool> ChangedAsync(HttpClient client, Guid id, JsonObject plan)
    {
        using var response = await UpdateAsync(client, id, plan);
        return (await AccountNamesApi.OkAsync(response))["changeWaits"]!.GetValue<bool>();
    }

    /// <summary>Publishes, closes, joins or leaves a community.</summary>
    public static Task<HttpResponseMessage> ActAsync(HttpClient client, Guid id, string action) =>
        client.PostAsync(new Uri($"{Communities}/{id}/{action}", UriKind.Relative), content: null);

    /// <summary>Joins a community and returns the status this led to.</summary>
    public static async Task<string> JoinedAsync(HttpClient client, Guid id)
    {
        using var response = await ActAsync(client, id, "join");
        return (await AccountNamesApi.OkAsync(response))["status"]!.GetValue<string>();
    }

    public static Task<HttpResponseMessage> InviteAsync(HttpClient client, Guid id, Guid userId) =>
        client.PostAsJsonAsync(new Uri($"{Communities}/{id}/invitations", UriKind.Relative), new { userId });

    public static Task<HttpResponseMessage> TransferAsync(HttpClient client, Guid id, Guid userId) =>
        client.PostAsJsonAsync(new Uri($"{Communities}/{id}/transfer", UriKind.Relative), new { userId });

    /// <summary>Accepts or declines a request.</summary>
    public static Task<HttpResponseMessage> AnswerAsync(HttpClient client, Guid id, Guid userId, string answer) =>
        client.PostAsync(new Uri($"{Communities}/{id}/members/{userId}/{answer}", UriKind.Relative), content: null);

    public static Task<HttpResponseMessage> RemoveAsync(HttpClient client, Guid id, Guid userId, bool ban = false) =>
        client.PostAsJsonAsync(new Uri($"{Communities}/{id}/members/{userId}/remove", UriKind.Relative), new { ban });

    public static Task<HttpResponseMessage> RoleAsync(HttpClient client, Guid id, Guid userId, string role) =>
        client.PutAsJsonAsync(new Uri($"{Communities}/{id}/members/{userId}/role", UriKind.Relative), new { role });

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid id) =>
        DiscoveryProfileApi.GetAsync(client, $"{Communities}/{id}");

    /// <summary>A community that the person can open.</summary>
    public static async Task<JsonObject> OpenedAsync(HttpClient client, Guid id)
    {
        using var response = await GetAsync(client, id);
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>One value of the card of a community.</summary>
    public static async Task<string?> CardAsync(HttpClient client, Guid id, string name) =>
        (await OpenedAsync(client, id))["card"]![name]?.ToString();

    public static Task<HttpResponseMessage> BrowseAsync(HttpClient client, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, Communities + query);

    /// <summary>The communities a person finds.</summary>
    public static async Task<Guid[]> SeenAsync(HttpClient client, string query = "") =>
        [.. (await ItemsAsync(BrowseAsync(client, query))).Select(item => item!["communityId"]!.GetValue<Guid>())];

    public static Task<HttpResponseMessage> MembersAsync(HttpClient client, Guid id, string query) =>
        DiscoveryProfileApi.GetAsync(client, $"{Communities}/{id}/members{query}");

    /// <summary>The people with one status.</summary>
    public static async Task<Guid[]> PeopleOfAsync(HttpClient client, Guid id, string status = "accepted") =>
        [.. (await ItemsAsync(MembersAsync(client, id, "?status=" + status)))
            .Select(item => item!["person"]!["userId"]!.GetValue<Guid>())];

    /// <summary>Asserts that a call finds nothing.</summary>
    public static Task NotFoundAsync(Task<HttpResponseMessage> call) =>
        RefusedAsync(call, HttpStatusCode.NotFound, "not_found");

    /// <summary>Asserts that the state of a community does not allow a call.</summary>
    public static Task ConflictAsync(Task<HttpResponseMessage> call, string code) =>
        RefusedAsync(call, HttpStatusCode.Conflict, code);

    /// <summary>Asserts that the caller sees the community and lacks the role.</summary>
    public static Task RoleRequiredAsync(Task<HttpResponseMessage> call) =>
        RefusedAsync(call, HttpStatusCode.Forbidden, "role_required");

    /// <summary>
    /// Asserts what every operation refuses: a caller who is signed out, without the scope or without a birth date, and
    /// everyone while Communities is switched off.
    /// </summary>
    public static async Task AssertGuardedAsync(ConnectionsApi people, Func<HttpClient, Task<HttpResponseMessage>> call)
    {
        await DiscoveryProfileApi.AssertClosedAsync(people.Api, call, ChatApi.ChatScope);
        using var asha = await people.HiddenAsync();
        people.Switches.On.Remove(DiscoveryFeature.Communities);
        await NotFoundAsync(call(asha.Client));
        people.Switches.On.Add(DiscoveryFeature.Communities);
    }

    /// <summary>
    /// Asserts who may do something that needs a role: nobody who does not see the community, and not a member or
    /// moderator, or not an admin either when it needs the owner.
    /// </summary>
    public static async Task AssertNeedsRoleAsync(ConnectionsApi people, bool ownerOnly,
        Func<HttpClient, Guid, Guid, Task<HttpResponseMessage>> call)
    {
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var id = await OpenedByStaffAsync(people, asha.Client, ("visibility", "private"));
        await RoleRequiredAsync(call(bikash.Client, id, chandra.Id));
        await JoinedAsync(bikash.Client, id);
        await RoleRequiredAsync(call(bikash.Client, id, chandra.Id));
        await SafetyApi.DoneAsync(RoleAsync(asha.Client, id, bikash.Id, ownerOnly ? "admin" : "moderator"));
        await RoleRequiredAsync(call(bikash.Client, id, chandra.Id));
        await SafetyApi.DoneAsync(RemoveAsync(asha.Client, id, bikash.Id, ban: true));
        await NotFoundAsync(call(bikash.Client, id, chandra.Id));
        await NotFoundAsync(call(asha.Client, Guid.NewGuid(), chandra.Id));
    }

    /// <summary>A read-only community: its owner's account ended while there was no admin.</summary>
    public static async Task<Guid> OwnerlessAsync(ConnectionsApi people, Member owner, params Member[] members)
    {
        var id = await OpenedByStaffAsync(people, owner.Client);
        foreach (var member in members)
        {
            await JoinedAsync(member.Client, id);
        }

        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, owner.Email);
        return id;
    }

    /// <summary>The types of a person's notifications about one community, the newest first.</summary>
    public static Task<string[]> ToldAsync(ConnectionsApi people, HttpClient client, Guid id) =>
        ActivitiesApi.ToldAsync(people, client, id);

    /// <summary>One person's row as "state role".</summary>
    public static Task<string> StandingAsync(Guid id, Guid userId) => StaffApi.OwnerScalarAsync<string>(
        "SELECT concat_ws(' ', state, role) FROM wecan.community_members WHERE community_id = $1 AND user_id = $2", id,
        userId);
}
