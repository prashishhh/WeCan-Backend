using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Now.KeepNowTime;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that start sessions of WE CAN NOW, invite and answer.</summary>
/// <remarks>All tests share one database, so each test that lists sessions uses an area of its own.</remarks>
internal static class NowApi
{
    public const string Sessions = "/api/v1/now/sessions";
    public const string Invitations = "/api/v1/now/invitations";
    public const string Own = "/api/v1/now/me";

    /// <summary>The API with WE CAN NOW switched on, and people who may also chat.</summary>
    public static ConnectionsApi People()
    {
        var people = ChatApi.People();
        people.Switches.On.Add(DiscoveryFeature.Now);
        return people;
    }

    /// <summary>A visible person in an area, who looks for study and friendship.</summary>
    public static Task<Member> PersonAsync(ConnectionsApi people, string area) =>
        PeopleApi.PersonAsync(people, ("areaCode", area));

    /// <summary>Valid choices, with any of them replaced.</summary>
    public static JsonObject Choices(params (string Name, JsonNode? Value)[] changes)
    {
        var choices = new JsonObject
        {
            ["minutes"] = 60,
            ["intents"] = new JsonArray("friendship"),
            ["audience"] = "nearby"
        };
        foreach (var (name, value) in changes)
        {
            choices[name] = value;
        }

        return choices;
    }

    public static Task<HttpResponseMessage> StartAsync(HttpClient client, JsonObject? choices = null) =>
        client.PostAsJsonAsync(new Uri(Sessions, UriKind.Relative), choices ?? Choices());

    /// <summary>Starts a session, which must be accepted, and returns its identifier.</summary>
    public static async Task<Guid> StartedAsync(HttpClient client, params (string Name, JsonNode? Value)[] changes)
    {
        using var response = await StartAsync(client, Choices(changes));
        Assert.True(response.StatusCode == HttpStatusCode.Created,
            $"The start answered {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await RegistrationApi.ReadObjectAsync(response))["sessionId"]!.GetValue<Guid>();
    }

    public static Task<HttpResponseMessage> BrowseAsync(HttpClient client, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, Sessions + query);

    /// <summary>The sessions a person sees.</summary>
    public static async Task<Guid[]> SeenAsync(HttpClient client, string query = "") =>
        [.. (await ItemsAsync(BrowseAsync(client, query))).Select(item => item!["sessionId"]!.GetValue<Guid>())];

    /// <summary>The person's own open session, or null.</summary>
    public static async Task<JsonObject?> OwnAsync(HttpClient client)
    {
        using var response = await DiscoveryProfileApi.GetAsync(client, Own);
        return (await AccountNamesApi.OkAsync(response))["session"]?.AsObject();
    }

    /// <summary>Pauses, resumes or ends a session.</summary>
    public static Task<HttpResponseMessage> ChangeAsync(HttpClient client, Guid sessionId, string action) =>
        client.PostAsync(new Uri($"{Sessions}/{sessionId}/{action}", UriKind.Relative), content: null);

    /// <summary>Asks for a longer session. The minutes count from its start.</summary>
    public static Task<HttpResponseMessage> ExtendAsync(HttpClient client, Guid sessionId, int minutes) =>
        client.PostAsJsonAsync(new Uri($"{Sessions}/{sessionId}/extend", UriKind.Relative),
            new JsonObject { ["minutes"] = minutes });

    /// <summary>One session of somebody else, or one invitation, opened by its identifier.</summary>
    public static async Task<JsonObject> OpenedAsync(HttpClient client, string list, Guid id)
    {
        using var response = await DiscoveryProfileApi.GetAsync(client, $"{list}/{id}");
        return await AccountNamesApi.OkAsync(response);
    }

    public static Task<HttpResponseMessage> InviteAsync(HttpClient client, Guid sessionId, string? note = null) =>
        client.PostAsJsonAsync(new Uri($"{Sessions}/{sessionId}/invitations", UriKind.Relative),
            new JsonObject { ["note"] = note });

    /// <summary>Sends an invitation that is accepted for delivery, and returns its identifier.</summary>
    public static async Task<Guid> InvitedAsync(HttpClient client, Guid sessionId, string? note = null)
    {
        using var response = await InviteAsync(client, sessionId, note);
        Assert.True(response.StatusCode == HttpStatusCode.Created,
            $"The invitation answered {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await RegistrationApi.ReadObjectAsync(response))["invitationId"]!.GetValue<Guid>();
    }

    /// <summary>Accepts, declines or cancels an invitation.</summary>
    public static Task<HttpResponseMessage> AnswerAsync(HttpClient client, Guid invitationId, string action) =>
        client.PostAsync(new Uri($"{Invitations}/{invitationId}/{action}", UriKind.Relative), content: null);

    /// <summary>Accepts an invitation and returns the chat it opened.</summary>
    public static async Task<Guid> AcceptedAsync(HttpClient client, Guid invitationId)
    {
        using var response = await AnswerAsync(client, invitationId, "accept");
        return (await AccountNamesApi.OkAsync(response))["conversationId"]!.GetValue<Guid>();
    }

    public static Task<HttpResponseMessage> ListAsync(HttpClient client, string query = "?direction=received") =>
        DiscoveryProfileApi.GetAsync(client, Invitations + query);

    /// <summary>Closes finished sessions and tells about ending ones, as the background service does.</summary>
    public static async Task KeepTimeAsync(ConnectionsApi people)
    {
        await using var scope = people.Api.Registration.Host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<KeepNowTimeHandler>().HandleAsync(CancellationToken.None);
    }

    public static Task<short> SessionStatusAsync(ConnectionsApi people, Guid id) =>
        people.Api.Registration.ScalarAsync<short>("SELECT status FROM wecan.now_sessions WHERE id = $1", id);

    public static Task<short> InvitationStatusAsync(ConnectionsApi people, Guid id) =>
        people.Api.Registration.ScalarAsync<short>("SELECT status FROM wecan.now_invitations WHERE id = $1", id);

    /// <summary>The types of a person's notifications about WE CAN NOW, the newest first.</summary>
    public static async Task<string[]> ToldAsync(ConnectionsApi people, HttpClient client)
    {
        await people.DispatchAsync();
        return [.. (await ItemsAsync(NotificationsAsync(client)))
            .Select(item => item!["type"]!.GetValue<string>())
            .Where(type => type.StartsWith("now_", StringComparison.Ordinal))];
    }
}
