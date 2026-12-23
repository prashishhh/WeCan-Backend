using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationApi;
using static WeCan.Api.IntegrationTests.RegistrationProfileApi;

namespace WeCan.Api.IntegrationTests;

public sealed class SuggestUsernamesTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var id = await WithDetailsAsync(api, client);
        await api.ExecuteAsync("INSERT INTO wecan.username_holds VALUES ('evasmith', $1)",
            api.Clock.GetUtcNow().AddDays(30));
        using var response = await SuggestAsync(client);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var body = await ReadObjectAsync(response);
        Assert.Single(body);
        var names = body["suggestions"]!.AsArray().Select(node => node!.GetValue<string>()).ToArray();
        Assert.Equal(5, names.Length);
        Assert.Equal(5, names.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal("eva.smith", names[0]);
        Assert.DoesNotContain("evasmith", names);
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND username IS NULL", id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        using var missing = await SuggestAsync(client);
        await AssertChallengeAsync(missing);
        await AuthenticateAsync(api, client);
        using var early = await SuggestAsync(client);
        await AssertProblemAsync(early, HttpStatusCode.Conflict, "step_required");
        using var forged = await PostAsync(client, Suggestions, """{"fullName":"Somebody Else"}""");
        await AssertProblemAsync(forged, HttpStatusCode.BadRequest, "invalid_input");
    }
}
