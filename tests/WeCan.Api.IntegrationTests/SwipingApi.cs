using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.People.PersonChoices;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that show cards and swipe them, with People and swiping switched on.</summary>
internal static class SwipingApi
{
    public static ConnectionsApi People()
    {
        var people = ChatApi.People();
        people.Switches.On.Add(DiscoveryFeature.Swiping);
        return people;
    }

    public static Task<HttpResponseMessage> CardsAsync(HttpClient client, string query = "") =>
        DiscoveryProfileApi.GetAsync(client, $"{PeopleApi.People}/cards{query}");

    /// <summary>The people on the next cards.</summary>
    public static async Task<Guid[]> ShownAsync(HttpClient client, string query) =>
        [.. (await ItemsAsync(CardsAsync(client, query))).Select(item => item!["userId"]!.GetValue<Guid>())];

    public static Task<HttpResponseMessage> ChooseAsync(HttpClient client, Guid otherId, string? choice) =>
        client.PutAsJsonAsync(Choice(otherId), new JsonObject { ["choice"] = choice });

    /// <summary>Swipes, and returns the answer.</summary>
    public static async Task<JsonObject> ChosenAsync(HttpClient client, Guid otherId, string choice = "connect")
    {
        using var response = await ChooseAsync(client, otherId, choice);
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>Swipes, and asserts that the answer says nothing about the other person.</summary>
    public static async Task SavedAsync(HttpClient client, Guid otherId, string choice = "connect") =>
        Assert.Equal("""{"state":"saved","connectionId":null,"conversationId":null}""",
            (await ChosenAsync(client, otherId, choice)).ToJsonString());

    public static Task<HttpResponseMessage> UndoAsync(HttpClient client, Guid otherId) =>
        client.DeleteAsync(Choice(otherId));

    /// <summary>How many choices the two people have about each other.</summary>
    public static Task<long> KeptAsync(ConnectionsApi people, Member one, Member other) =>
        StaffApi.OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.people_choices WHERE user_id IN ($1, $2) AND other_id IN ($1, $2)", one.Id,
            other.Id);

    /// <summary>Tidies choices, as the background service does.</summary>
    public static async Task CleanUpChoicesAsync(ConnectionsApi people)
    {
        await using var scope = people.Api.Registration.Host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IPersonChoices>()
            .CleanUpAsync(people.Api.Registration.Clock.GetUtcNow(), CancellationToken.None);
    }

    private static Uri Choice(Guid otherId) => new($"{PeopleApi.People}/{otherId}/choice", UriKind.Relative);
}
