using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.RegistrationProfileApi;

namespace WeCan.Api.IntegrationTests;

[Collection(RegistrationDocuments.Name)]
public sealed class SaveRegistrationConsentsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var id = await BeforeConsentsAsync(api, client, NewUsername());
        var documents = await DocumentsAsync(client);

        using var first = await PutAsync(client, Consents, RequiredDecisions(documents, "accept"));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True(first.Headers.CacheControl?.NoStore);
        var body = await ReadObjectAsync(first);
        Assert.Equal("complete", body["nextStep"]!.GetValue<string>());
        var saved = body["decisions"]!.AsArray();
        Assert.Equal(["terms", "privacy", "marketing"],
            saved.Select(node => node!["documentType"]!.GetValue<string>()));
        Assert.Equal(["accept", "acknowledge", "accept"], saved.Select(node => node!["action"]!.GetValue<string>()));
        Assert.All(saved, node => Assert.Equal(5, node!.AsObject().Count));

        // A retry keeps the first times. Leaving marketing out removes the earlier opt-in.
        using var retry = await PutAsync(client, Consents, RequiredDecisions(documents, "accept"));
        Assert.True(JsonNode.DeepEquals(body, await ReadObjectAsync(retry)));
        using var withdrawn = await PutAsync(client, Consents, RequiredDecisions(documents));
        var remaining = (await ReadObjectAsync(withdrawn))["decisions"]!.AsArray();
        Assert.Equal(2, remaining.Count);
        Assert.Equal(saved[0]!["recordedAt"]!.GetValue<DateTimeOffset>(),
            remaining[0]!["recordedAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal(2, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registration_consents WHERE pending_registration_id = $1", id));

        // Declining marketing is recorded as a decision, never as an opt-in.
        using var declined = await PutAsync(client, Consents, RequiredDecisions(documents, "decline"));
        Assert.Equal("decline", (await ReadObjectAsync(declined))["decisions"]![2]!["action"]!.GetValue<string>());

        using var progress = await ProgressAsync(client);
        Assert.Equal("complete", (await ReadObjectAsync(progress))["nextStep"]!.GetValue<string>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        using var missing = await PutAsync(client, Consents, """{"decisions":[]}""");
        await AssertChallengeAsync(missing);

        var id = await AuthenticateAsync(api, client);
        var documents = await DocumentsAsync(client);
        using var early = await PutAsync(client, Consents, RequiredDecisions(documents));
        await AssertProblemAsync(early, HttpStatusCode.Conflict, "step_required");
        using var details = await PutAsync(client, Details, AdultDetails);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        using var selection = await PutAsync(client, Selection, $$"""{"username":"{{NewUsername()}}"}""");
        Assert.Equal(HttpStatusCode.OK, selection.StatusCode);

        var terms = documents["terms"];
        var privacy = documents["privacy"];
        var marketing = documents["marketing"];
        var invalid = new[]
        {
            """{"decisions":[]}""",
            """{"decisions":null}""",
            "{}",
            Decisions((terms.Id, terms.Version, "accept")),
            Decisions((terms.Id, terms.Version, "accept"), (privacy.Id, privacy.Version, "accept")),
            Decisions((terms.Id, terms.Version, "acknowledge"), (privacy.Id, privacy.Version, "acknowledge")),
            Decisions((terms.Id, terms.Version, "decline"), (privacy.Id, privacy.Version, "acknowledge")),
            Decisions((terms.Id, terms.Version, "withdraw"), (privacy.Id, privacy.Version, "acknowledge")),
            Decisions((terms.Id, terms.Version, "ACCEPT"), (privacy.Id, privacy.Version, "acknowledge")),
            Decisions((terms.Id, "2", "accept"), (privacy.Id, privacy.Version, "acknowledge")),
            Decisions((Guid.NewGuid(), terms.Version, "accept"), (privacy.Id, privacy.Version, "acknowledge")),
            Decisions((terms.Id, terms.Version, "accept"), (terms.Id, terms.Version, "accept"),
                (privacy.Id, privacy.Version, "acknowledge")),
            Decisions((terms.Id, terms.Version, "accept"), (privacy.Id, privacy.Version, "acknowledge"),
                (marketing.Id, marketing.Version, "acknowledge")),
            Decisions((terms.Id, terms.Version, "accept"), (privacy.Id, privacy.Version, "acknowledge"),
                (marketing.Id, marketing.Version, "accept"), (marketing.Id, marketing.Version, "decline")),
            $$"""{"decisions":[{"documentId":"{{terms.Id}}","version":"{{terms.Version}}","action":"accept","recordedAt":"2020-01-01T00:00:00Z"},{"documentId":"{{privacy.Id}}","version":"{{privacy.Version}}","action":"acknowledge"}]}""",
            $$"""{"decisions":[{"documentId":"{{terms.Id}}","version":"{{terms.Version}}","action":"accept"},{"documentId":"{{privacy.Id}}","version":"{{privacy.Version}}","action":"acknowledge"}],"accountId":"{{id}}"}"""
        };
        foreach (var input in invalid)
        {
            using var response = await PutAsync(client, Consents, input);
            await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input");
        }

        // Scheduled versions and unrelated policies are unknown to registration.
        foreach (var (type, version) in new[] { ("marketing", "scheduled"), ("fitness", "1") })
        {
            var other = await api.ScalarAsync<Guid>(
                "SELECT id FROM wecan.consent_documents WHERE document_type = $1 AND version = $2", type, version);
            using var response = await PutAsync(client, Consents, Decisions((terms.Id, terms.Version, "accept"),
                (privacy.Id, privacy.Version, "acknowledge"), (other, version, "accept")));
            await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input");
        }

        using var query = await PutAsync(client, Consents + "?draftId=" + id, RequiredDecisions(documents));
        await AssertProblemAsync(query, HttpStatusCode.BadRequest, "invalid_input");
        Assert.Equal(0, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registration_consents WHERE pending_registration_id = $1", id));

        api.Clock.Advance(TimeSpan.FromMinutes(30));
        using var expired = await PutAsync(client, Consents, RequiredDecisions(documents));
        await AssertChallengeAsync(expired);
        Assert.Equal(0, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registration_consents WHERE pending_registration_id = $1", id));
    }

    [Fact]
    public async Task AnotherDraftsCredentialCannotChangeDecisionsAsync()
    {
        await using var api = new RegistrationApi();
        using var owner = api.Host.CreateClient();
        var ownerDraft = await ReadyAsync(api, owner, NewUsername(), marketing: "accept");
        using var other = api.Host.CreateClient();
        var otherDraft = await BeforeConsentsAsync(api, other, NewUsername());
        other.DefaultRequestHeaders.Add("X-Registration-Id", ownerDraft.ToString());
        using var saved = await PutAsync(other, Consents, RequiredDecisions(await DocumentsAsync(other)));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        Assert.Equal(3, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registration_consents WHERE pending_registration_id = $1", ownerDraft));
        Assert.Equal(2, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registration_consents WHERE pending_registration_id = $1", otherDraft));
    }
}
