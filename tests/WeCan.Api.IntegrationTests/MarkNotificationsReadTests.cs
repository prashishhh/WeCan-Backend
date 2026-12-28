using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>MarkNotificationsRead: the caller's own, and never one that came after the given time.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class MarkNotificationsReadTests
{
    private static Task<HttpResponseMessage> ReadAsync(HttpClient client, JsonNode? until) =>
        client.PutAsJsonAsync(new Uri($"{Notifications}/read", UriKind.Relative), new JsonObject { ["until"] = until });

    private static async Task<JsonObject> ListAsync(HttpClient client)
    {
        using var response = await NotificationsAsync(client);
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>Whether each notification is read, the newest first.</summary>
    private static async Task<IReadOnlyList<bool>> StatesAsync(HttpClient client) =>
        [.. (await ListAsync(client))["items"]!.AsArray().Select(item => item!["read"]!.GetValue<bool>())];

    private static async Task ToldAsync(ConnectionsApi people, Member asha)
    {
        using var other = await people.VisibleAsync();
        await SentAsync(other.Client, asha.Id);
        await people.DispatchAsync();
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        await ToldAsync(people, asha);
        await ToldAsync(people, asha);
        var newest = (await ListAsync(asha.Client))["items"]![0]!["createdAt"]!;

        // One arrives between the list and the call.
        await ToldAsync(people, asha);
        await DoneAsync(ReadAsync(asha.Client, newest.DeepClone()));
        Assert.Equal([false, true, true], await StatesAsync(asha.Client));
        Assert.Equal(1, (await ListAsync(asha.Client))["unreadCount"]!.GetValue<int>());

        // The same time once more changes nothing, in another time zone either.
        var elsewhere = newest.GetValue<DateTimeOffset>().ToOffset(new TimeSpan(5, 45, 0));
        await DoneAsync(ReadAsync(asha.Client, elsewhere));
        Assert.Equal([false, true, true], await StatesAsync(asha.Client));

        await DoneAsync(ReadAsync(asha.Client, people.Api.Registration.Clock.GetUtcNow()));
        Assert.Equal([true, true, true], await StatesAsync(asha.Client));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        var now = people.Api.Registration.Clock.GetUtcNow();
        await AssertClosedAsync(people.Api, client => ReadAsync(client, now));

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        await SentAsync(asha.Client, bikash.Id);
        await people.DispatchAsync();
        var later = people.Api.Registration.Clock.GetUtcNow().AddDays(1);
        await DoneAsync(ReadAsync(asha.Client, later));
        Assert.Equal([false], await StatesAsync(bikash.Client));

        // What the list leaves out was not read, and is still new when the person is back.
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", asha.Id);
        await DoneAsync(ReadAsync(bikash.Client, later));
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 1 WHERE id = $1", asha.Id);
        Assert.Equal([false], await StatesAsync(bikash.Client));

        using var missing = await ReadAsync(bikash.Client, null);
        Assert.Equal("until", (await AssertProblemAsync(missing, HttpStatusCode.BadRequest, "invalid_input"))["field"]!
            .GetValue<string>());
        using var wrong = await ReadAsync(bikash.Client, "yesterday");
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal([false], await StatesAsync(bikash.Client));
    }
}
