using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.People;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.PeopleApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>FindPersonByUsername: one exact name, and one answer for everybody who cannot be seen (decision C44).</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class FindPersonByUsernameTests
{
    private static Task<HttpResponseMessage> FindAsync(HttpClient client, string? username) =>
        DiscoveryProfileApi.GetAsync(client,
            $"{People}/by-username" + (username is null ? "" : $"?username={Uri.EscapeDataString(username)}"));

    private static Task<string> NameAsync(ConnectionsApi people, Guid userId) =>
        people.Api.Registration.ScalarAsync<string>("SELECT username FROM wecan.users WHERE id = $1", userId);

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await PersonAsync(people, ("intents", new JsonArray("study")),
            ("interests", new JsonArray("music")));
        using var bikash = await PersonAsync(people, ("intents", new JsonArray("professional_networking")),
            ("interests", new JsonArray("trekking")));
        var name = await NameAsync(people, bikash.Id);

        // The two want different things and share nothing, so the list leaves one out. The name still finds them.
        Assert.DoesNotContain(bikash.Id, await FoundAsync(asha.Client, "?limit=50"));
        using var found = await FindAsync(asha.Client, name.ToUpperInvariant());
        var text = await found.Content.ReadAsStringAsync();
        var profile = await AccountNamesApi.OkAsync(found);
        Assert.Equal((await ProfileAsync(asha.Client, bikash.Id))["person"]!["userId"]!.GetValue<Guid>(),
            profile["person"]!["userId"]!.GetValue<Guid>());
        Assert.Equal(["person", "bio", "interests", "languages", "photos", "request"],
            profile.Select(member => member.Key));
        Assert.DoesNotContain(bikash.Email, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var name = await NameAsync(people, bikash.Id);
        await AssertClosedAsync(people.Api, client => FindAsync(client, name));
        async Task AssertGoneAsync(HttpClient client, string? username)
        {
            using var response = await FindAsync(client, username);
            await AssertProblemAsync(response, HttpStatusCode.NotFound, "not_found");
        }

        // Nothing but the whole name finds anybody.
        foreach (var other in new[]
        {
            null, "", "@" + name, name[..^1], name + "%", "%", "_____", bikash.Email,
            "nobody_" + Guid.NewGuid().ToString("N")[..12], await NameAsync(people, asha.Id), "admin"
        })
        {
            await AssertGoneAsync(asha.Client, other);
        }

        using var hidden = await people.HiddenAsync();
        await AssertGoneAsync(asha.Client, await NameAsync(people, hidden.Id));
        using (var unfinished = await FindAsync(hidden.Client, name))
        {
            await AssertProblemAsync(unfinished, HttpStatusCode.Conflict, "profile_incomplete");
        }

        // Blocked either way, suspended, deactivated, leaving or banned: all look like a name that nobody has.
        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(bikash.Client, asha.Id));
        await AssertGoneAsync(asha.Client, name);
        await AssertGoneAsync(bikash.Client, await NameAsync(people, asha.Id));
        using var chandra = await people.VisibleAsync();
        var third = await NameAsync(people, chandra.Id);
        foreach (var status in new short[] { 2, 3, 4, 6 })
        {
            await people.Api.Registration.ExecuteAsync("""
                UPDATE wecan.users SET status = $2, deactivated_at = CASE WHEN $2 = 3 THEN now() END,
                    deletion_requested_at = CASE WHEN $2 = 4 THEN now() END,
                    deletion_due_at = CASE WHEN $2 = 4 THEN now() + interval '720 hours' END
                WHERE id = $1
                """, chandra.Id, status);
            await AssertGoneAsync(asha.Client, third);
        }

        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 1 WHERE id = $1",
            chandra.Id);
        using (var back = await FindAsync(asha.Client, third))
        {
            await AccountNamesApi.OkAsync(back);
        }

        people.Switches.On.Remove(DiscoveryFeature.People);
        await AssertGoneAsync(asha.Client, third);
    }

    [Fact]
    public async Task GuessesShareTheLimitOfProfilesAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        for (var i = 0; i < PeopleRules.ProfilesPerWindow; i++)
        {
            using var guess = i % 2 == 0
                ? await FindAsync(asha.Client, $"guess_{i}") : await OpenAsync(asha.Client, Guid.NewGuid());
            Assert.Equal(HttpStatusCode.NotFound, guess.StatusCode);
        }

        using var refused = await FindAsync(asha.Client, "one_more");
        await AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.True(refused.Headers.RetryAfter!.Delta > TimeSpan.Zero);
    }
}
