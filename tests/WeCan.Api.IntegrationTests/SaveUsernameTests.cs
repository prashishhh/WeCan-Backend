using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationApi;
using static WeCan.Api.IntegrationTests.RegistrationProfileApi;

namespace WeCan.Api.IntegrationTests;

public sealed class SaveUsernameTests
{
    private const string Candidate = """{"username":" Shared.Name "}""";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new RegistrationApi();
        using var one = api.Host.CreateClient();
        using var two = api.Host.CreateClient();
        var firstId = await WithDetailsAsync(api, one);
        var secondId = await WithDetailsAsync(api, two);
        var requests = new[] { one, two, one }.Select(async client =>
        {
            using var response = await PutAsync(client, Selection, Candidate);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"username":"shared.name","nextStep":"consents"}"""),
                await ReadObjectAsync(response)));
        });
        await Task.WhenAll(requests);
        using var edit = await PutAsync(one, Details, ValidDetails);
        Assert.Equal("consents", (await ReadObjectAsync(edit))["nextStep"]!.GetValue<string>());
        Assert.Equal(2, await api.CountAsync("""
            SELECT count(*) FROM wecan.pending_registrations WHERE id IN ($1, $2) AND username = 'shared.name'
            """, firstId, secondId));
        Assert.Equal(0, await api.CountAsync("SELECT count(*) FROM wecan.username_holds WHERE username = 'shared.name'"));
        Assert.Equal(0, await api.CountAsync("SELECT count(*) FROM wecan.users WHERE normalized_username = 'SHARED.NAME'"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        using var missing = await PutAsync(client, Selection, Candidate);
        await AssertChallengeAsync(missing);
        var id = await AuthenticateAsync(api, client);
        using var early = await PutAsync(client, Selection, Candidate);
        await AssertProblemAsync(early, HttpStatusCode.Conflict, "step_required");
        using var details = await PutAsync(client, Details, ValidDetails);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        foreach (var input in new[] { """{"username":"Admin"}""", """{"username":"a..b"}""",
            """{"username":"abc","draftId":"other"}""", """{"username":"abc","role":"admin"}""" })
        {
            using var invalid = await PutAsync(client, Selection, input);
            await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "invalid_input");
        }

        // The real list of banned words is asked, and names of the team are protected.
        foreach (var name in new[] { "bullshit_99", "harami", "wecan.team", "supp0rt" })
        {
            using var refused = await PutAsync(client, Selection, $$"""{"username":"{{name}}"}""");
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "name_not_allowed");
        }

        api.Clock.Advance(TimeSpan.FromMinutes(30));
        using var expired = await PutAsync(client, Selection, Candidate);
        await AssertChallengeAsync(expired);
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND username IS NULL", id));
    }

    [Fact]
    public async Task AssignedHandleIsExcludedFromEveryOperationAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        await AuthenticateAsync(api, client);
        using var details = await PutAsync(client, Details,
            """{"fullName":"Taken Handle","displayName":"Public","dateOfBirth":"1990-01-01"}""");
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);

        // An existing suspended account keeps its username. No status or ownership data may be disclosed.
        await api.ExecuteAsync("""
            UPDATE wecan.users SET username = 'takenhandle', normalized_username = 'TAKENHANDLE'
            WHERE id = '00000000-0000-0000-0000-000000000003'
            """);
        using var check = await CheckAsync(client, "TakenHandle");
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"username":"takenhandle","available":false}"""),
            await ReadObjectAsync(check)));
        using var suggestions = await SuggestAsync(client);
        var names = (await ReadObjectAsync(suggestions))["suggestions"]!.AsArray();
        Assert.Equal(5, names.Count);
        Assert.DoesNotContain(names, node => node!.GetValue<string>() == "takenhandle");
        using var save = await PutAsync(client, Selection, """{"username":"TAKENHANDLE"}""");
        await AssertProblemAsync(save, HttpStatusCode.Conflict, "username_unavailable");
    }

    [Fact]
    public async Task AvailabilityIsRecheckedAndAConflictPreservesTheSavedChoiceAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var id = await WithDetailsAsync(api, client);
        using var saved = await PutAsync(client, Selection, Candidate);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var check = await CheckAsync(client, "late.hold");
        Assert.True((await ReadObjectAsync(check))["available"]!.GetValue<bool>());
        await api.ExecuteAsync("INSERT INTO wecan.username_holds VALUES ('late.hold', $1)",
            api.Clock.GetUtcNow().AddDays(90));
        using var rejected = await PutAsync(client, Selection, """{"username":"LATE.HOLD"}""");
        await AssertProblemAsync(rejected, HttpStatusCode.Conflict, "username_unavailable");
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND username = 'shared.name'", id));
    }
}
