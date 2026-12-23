using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationApi;
using static WeCan.Api.IntegrationTests.RegistrationProfileApi;

namespace WeCan.Api.IntegrationTests;

[Collection(RegistrationDocuments.Name)]
public sealed class GetRegistrationProgressTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var email = NewAddress();
        var deadline = api.Clock.GetUtcNow().AddDays(1);
        var id = await AuthenticateAsync(api, client, email);
        using var empty = await ProgressAsync(client);
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.True(empty.Headers.CacheControl?.NoStore);
        var first = await ReadObjectAsync(empty);
        Assert.Equal("personalDetails", first["nextStep"]!.GetValue<string>());
        Assert.Null(first["fullName"]);
        Assert.Null(first["displayName"]);
        Assert.Null(first["dateOfBirth"]);
        Assert.Null(first["username"]);

        using var saved = await PutAsync(client, Details, ValidDetails);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using var partial = await ProgressAsync(client);
        var second = await ReadObjectAsync(partial);
        Assert.Equal("username", second["nextStep"]!.GetValue<string>());
        Assert.Equal("Éva Smith", second["fullName"]!.GetValue<string>());
        Assert.Equal("नमस्ते 🌿", second["displayName"]!.GetValue<string>());
        Assert.Equal("2009-01-01", second["dateOfBirth"]!.GetValue<string>());
        Assert.Null(second["username"]);

        using var selection = await PutAsync(client, Selection, """{"username":"Resume.Me"}""");
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);
        api.Clock.Advance(TimeSpan.FromMinutes(2));
        using var returning = api.Host.CreateClient();
        Assert.NotEqual(id, await AuthenticateAsync(api, returning, email));
        using var revoked = await ProgressAsync(client);
        await AssertChallengeAsync(revoked);
        using var resumed = await ProgressAsync(returning);
        Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        Assert.True(resumed.Headers.CacheControl?.NoStore);
        var body = await ReadObjectAsync(resumed);
        Assert.Equal("consents", body["nextStep"]!.GetValue<string>());
        Assert.Equal("resume.me", body["username"]!.GetValue<string>());
        Assert.Equal(deadline, body["draftExpiresAt"]!.GetValue<DateTimeOffset>());
        second["nextStep"] = "consents";
        second["username"] = "resume.me";
        Assert.True(JsonNode.DeepEquals(second, body));
        Assert.Equal(7, body.Count);
        Assert.DoesNotContain(email, body.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task OnlyCurrentRegistrationDocumentsAreReturnedAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        await WithDetailsAsync(api, client);
        using var response = await ProgressAsync(client);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var documents = (await ReadObjectAsync(response))["documents"]!.AsArray();
        Assert.Equal(3, documents.Count);
        foreach (var (type, action) in new[] { ("terms", "accept"), ("privacy", "acknowledge"), ("marketing", null) })
        {
            var document = Assert.Single(documents, node => node!["documentType"]!.GetValue<string>() == type)!;
            Assert.Equal(5, document.AsObject().Count);
            Assert.Equal(action, document["requiredAction"]?.GetValue<string>());
            Assert.Equal(1, await api.CountAsync("""
                SELECT count(*) FROM wecan.consent_documents
                WHERE id = $1 AND document_type = $2 AND version = $3 AND document_url = $4
                """, document["documentId"]!.GetValue<Guid>(), type, document["version"]!.GetValue<string>(),
                document["documentUrl"]!.GetValue<string>()));
        }
    }

    [Fact]
    public async Task AClientCannotSelectAnotherDraftOrSupplyAStepAsync()
    {
        await using var api = new RegistrationApi();
        using var owner = api.Host.CreateClient();
        var privateDraft = await WithDetailsAsync(api, owner);
        using var other = api.Host.CreateClient();
        await AuthenticateAsync(api, other);
        other.DefaultRequestHeaders.Add("X-Registration-Id", privateDraft.ToString());
        using var independent = await ProgressAsync(other);
        var body = await ReadObjectAsync(independent);
        Assert.Equal("personalDetails", body["nextStep"]!.GetValue<string>());
        Assert.Null(body["fullName"]);
        Assert.Null(body["dateOfBirth"]);

        using var forged = await other.GetAsync(new Uri($"{Progress}?registrationId={privateDraft}", UriKind.Relative));
        await AssertProblemAsync(forged, HttpStatusCode.BadRequest, "invalid_input");
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Progress, UriKind.Relative))
        {
            Content = new StringContent("""{"nextStep":"consents"}""", System.Text.Encoding.UTF8, "application/json")
        };
        using var supplied = await other.SendAsync(request);
        await AssertProblemAsync(supplied, HttpStatusCode.BadRequest, "invalid_input");
    }

    [Fact]
    public async Task ResumeNearExpiryDoesNotExtendTheDraftAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var email = NewAddress();
        var expiry = api.Clock.GetUtcNow().AddDays(1);
        await AuthenticateAsync(api, client, email);
        using var saved = await PutAsync(client, Details, ValidDetails);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        api.Clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromMinutes(1));
        using var returning = api.Host.CreateClient();
        await AuthenticateAsync(api, returning, email);
        using var live = await ProgressAsync(returning);
        var body = await ReadObjectAsync(live);
        Assert.Equal(expiry, body["draftExpiresAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal("username", body["nextStep"]!.GetValue<string>());
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        using var expired = await ProgressAsync(returning);
        await AssertChallengeAsync(expired);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        using var missing = await ProgressAsync(client);
        await AssertChallengeAsync(missing);
        var id = await WithDetailsAsync(api, client);
        using var forged = api.Host.CreateClient();
        forged.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", id.ToString());
        using var wrong = await ProgressAsync(forged);
        await AssertChallengeAsync(wrong);
        api.Clock.Advance(TimeSpan.FromMinutes(30));
        using var expired = await ProgressAsync(client);
        await AssertChallengeAsync(expired);
        Assert.DoesNotContain("Smith", await expired.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
