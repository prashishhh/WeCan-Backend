using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.RegistrationProfileApi;

namespace WeCan.Api.IntegrationTests;

[Collection(RegistrationDocuments.Name)]
public sealed class CompleteRegistrationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var email = NewAddress();
        var username = NewUsername();
        var id = await ReadyAsync(api, client, username, email, marketing: "decline");

        using var response = await CompleteAsync(client);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("/api/v1/users/me", response.Headers.Location?.OriginalString);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"status":"active","nextStep":"signIn"}"""),
            await ReadObjectAsync(response)));

        // One active, confirmed account with a hashed password, its profile and the exact consent history.
        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.users u JOIN wecan.user_profiles p ON p.user_id = u.id
            WHERE u.normalized_email = upper($1) AND u.email_confirmed AND u.status = 1 AND u.username = $2
              AND u.password_hash IS NOT NULL AND u.password_hash <> $3
              AND p.full_name = 'Asha Synthetic' AND p.display_name = 'Asha' AND p.date_of_birth = '1990-05-17'
            """, email, username, StrongPassword));
        Assert.Equal(3, await api.CountAsync("""
            SELECT count(*) FROM wecan.user_consents c JOIN wecan.users u ON u.id = c.user_id
            JOIN wecan.consent_documents d ON d.id = c.consent_document_id
            WHERE u.username = $1 AND ((d.document_type = 'terms' AND c.action = 1)
                OR (d.document_type = 'privacy' AND c.action = 2) OR (d.document_type = 'marketing' AND c.action = 3))
            """, username));

        // The draft, its credential and its decisions are gone, so the credential cannot be reused.
        Assert.Equal(0, await api.CountAsync("SELECT count(*) FROM wecan.pending_registrations WHERE id = $1", id));
        Assert.Equal(0, await api.CountAsync(
            "SELECT count(*) FROM wecan.registration_tokens WHERE pending_registration_id = $1", id));
        using var progress = await ProgressAsync(client);
        await AssertChallengeAsync(progress);
        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.user_security_events e JOIN wecan.users u ON u.id = e.user_id
            WHERE u.username = $1 AND e.event_type = 'registration.completed' AND e.session_id IS NULL
            """, username));
        var welcome = Assert.Single(api.Sender.Welcomed);
        Assert.Equal(email, welcome.Email, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(username, welcome.Username);

        // A repeated request and a new attempt with the same address both lead to sign-in, never a second account.
        using var repeated = await CompleteAsync(client);
        await AssertChallengeAsync(repeated);
        api.Clock.Advance(TimeSpan.FromMinutes(2));
        using var again = api.Host.CreateClient();
        var (registrationId, code) = await api.StartedAsync(again, email);
        using var verified = await VerifyAsync(again, registrationId, code);
        var body = await ReadObjectAsync(verified);
        Assert.Equal("accountExists", body["status"]!.GetValue<string>());
        Assert.Equal("signIn", body["nextStep"]!.GetValue<string>());
        Assert.Single(api.Sender.Welcomed);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        using var missing = await CompleteAsync(client);
        await AssertChallengeAsync(missing);

        var username = NewUsername();
        var id = await BeforeConsentsAsync(api, client, username);
        using var early = await CompleteAsync(client);
        await AssertProblemAsync(early, HttpStatusCode.Conflict, "step_required");
        using var consents = await PutAsync(client, Consents, RequiredDecisions(await DocumentsAsync(client)));
        Assert.Equal(HttpStatusCode.OK, consents.StatusCode);

        foreach (var (password, code) in new[]
        {
            ("", "password_too_short"),
            ("fourteen chars", "password_too_short"),
            (new string('a', 129), "password_too_long"),
            ("synthetic blocked value", "password_blocked")
        })
        {
            using var rejected = await CompleteAsync(client, password);
            await AssertProblemAsync(rejected, HttpStatusCode.BadRequest, code);
        }

        // The password may be left out only by a Google or Apple sign-up; an email sign-up without one is too short.
        foreach (var input in new[] { "{}", """{"password":null}""" })
        {
            using var withoutPassword = await PostAsync(client, Complete, input);
            await AssertProblemAsync(withoutPassword, HttpStatusCode.BadRequest, "password_too_short");
        }

        foreach (var input in new[] {
            $$"""{"password":"{{StrongPassword}}","emailConfirmed":true}""",
            $$"""{"password":"{{StrongPassword}}","username":"admin"}""" })
        {
            using var invalid = await PostAsync(client, Complete, input);
            await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "invalid_input");
        }

        using var query = await PostAsync(client, Complete + "?draftId=" + id,
            new JsonObject { ["password"] = StrongPassword }.ToJsonString());
        await AssertProblemAsync(query, HttpStatusCode.BadRequest, "invalid_input");

        // A rejected attempt keeps the draft so the person can choose another password before the deadline.
        Assert.Equal(1, await api.CountAsync("SELECT count(*) FROM wecan.pending_registrations WHERE id = $1", id));
        Assert.Equal(0, await api.CountAsync("SELECT count(*) FROM wecan.users WHERE username = $1", username));
        Assert.Empty(api.Sender.Welcomed);

        api.Clock.Advance(TimeSpan.FromMinutes(30));
        using var expired = await CompleteAsync(client);
        await AssertChallengeAsync(expired);
        Assert.Equal(0, await api.CountAsync("SELECT count(*) FROM wecan.users WHERE username = $1", username));
    }

    [Fact]
    public async Task ConcurrentSubmissionsCreateOneAccountAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var username = NewUsername();
        await ReadyAsync(api, client, username);
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => CompleteAsync(client)));
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
            Assert.Equal(3, responses.Count(response => response.StatusCode == HttpStatusCode.Unauthorized));
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        Assert.Equal(1, await api.CountAsync("SELECT count(*) FROM wecan.users WHERE username = $1", username));
        Assert.Single(api.Sender.Welcomed);
    }

    [Fact]
    public async Task UsernameTakenBeforeCompletionIsRefusedAsync()
    {
        await using var api = new RegistrationApi();
        using var first = api.Host.CreateClient();
        using var second = api.Host.CreateClient();
        var username = NewUsername();
        await ReadyAsync(api, first, username);
        var secondDraft = await ReadyAsync(api, second, username);

        using var created = await CompleteAsync(first);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        using var taken = await CompleteAsync(second);
        await AssertProblemAsync(taken, HttpStatusCode.Conflict, "username_unavailable");
        Assert.Equal(1, await api.CountAsync("SELECT count(*) FROM wecan.users WHERE username = $1", username));
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE id = $1", secondDraft));

        // A held name is refused the same way, without saying why.
        using var third = api.Host.CreateClient();
        var held = NewUsername();
        await ReadyAsync(api, third, held);
        await api.ExecuteAsync("INSERT INTO wecan.username_holds VALUES ($1, now() + interval '30 days')", held);
        using var refused = await CompleteAsync(third);
        await AssertProblemAsync(refused, HttpStatusCode.Conflict, "username_unavailable");
        Assert.Single(api.Sender.Welcomed);
    }

    [Fact]
    public async Task NewMaterialTermsRequireFreshConsentAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var username = NewUsername();
        var id = await ReadyAsync(api, client, username);
        var accepted = await DocumentsAsync(client);
        var version = "test-" + Guid.NewGuid().ToString("N");
        try
        {
            // A non-material update keeps earlier decisions valid, exactly as the account trigger does.
            await OwnerExecuteAsync($"""
                INSERT INTO wecan.consent_documents VALUES
                    (gen_random_uuid(), 'terms', '{version}-minor', 'https://example.invalid/minor', now(), false)
                """);
            using var progress = await ProgressAsync(client);
            Assert.Equal("complete", (await ReadObjectAsync(progress))["nextStep"]!.GetValue<string>());

            await OwnerExecuteAsync($"""
                INSERT INTO wecan.consent_documents VALUES
                    (gen_random_uuid(), 'terms', '{version}', 'https://example.invalid/terms-next', now(), true)
                """);
            using var outdated = await CompleteAsync(client);
            await AssertProblemAsync(outdated, HttpStatusCode.Conflict, "consent_outdated");
            using var stale = await PutAsync(client, Consents, RequiredDecisions(accepted));
            await AssertProblemAsync(stale, HttpStatusCode.Conflict, "consent_outdated");
            using var resumed = await ProgressAsync(client);
            Assert.Equal("consents", (await ReadObjectAsync(resumed))["nextStep"]!.GetValue<string>());
            Assert.Equal(0, await api.CountAsync("SELECT count(*) FROM wecan.users WHERE username = $1", username));

            // Accepting the new version unblocks completion. Its record is then kept with the account.
            var current = await DocumentsAsync(client);
            Assert.Equal(version, current["terms"].Version);
            using var renewed = await PutAsync(client, Consents, RequiredDecisions(current));
            Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
            using var created = await CompleteAsync(client);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            Assert.Equal(0, await api.CountAsync("SELECT count(*) FROM wecan.pending_registrations WHERE id = $1", id));
        }
        finally
        {
            // Retire the test versions so later tests see the fixture documents. History rows keep them referenced,
            // so they move to the far past, behind the fixture versions, instead of being deleted.
            await OwnerExecuteAsync($"""
                UPDATE wecan.consent_documents SET published_at = '2000-01-01', is_material = false
                WHERE document_type = 'terms' AND version LIKE '{version}%'
                """);
        }
    }

    [Fact]
    public async Task UnpublishedRequiredDocumentsAreReportedAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        await BeforeConsentsAsync(api, client, NewUsername());
        var documents = await DocumentsAsync(client);
        try
        {
            await OwnerExecuteAsync("""
                UPDATE wecan.consent_documents SET published_at = published_at + interval '100 years'
                WHERE document_type = 'privacy'
                """);
            using var unavailable = await PutAsync(client, Consents, RequiredDecisions(documents));
            await AssertProblemAsync(unavailable, HttpStatusCode.ServiceUnavailable, "consent_unavailable");
        }
        finally
        {
            await OwnerExecuteAsync("""
                UPDATE wecan.consent_documents SET published_at = published_at - interval '100 years'
                WHERE document_type = 'privacy'
                """);
        }
    }

    [Fact]
    public async Task DatabaseFailureCreatesNothingAndSendsNothingAsync()
    {
        await using var api = new RegistrationApi();
        var socket = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        await using var offline = api.Host.WithWebHostBuilder(builder => builder.UseSetting(
            "ConnectionStrings:WeCanAccounts", $"Host={socket};Database=postgres;Username=wecan_accounts;Timeout=1"));
        using var client = offline.CreateClient();
        var username = NewUsername();
        var id = await ReadyAsync(api, client, username);
        using var response = await CompleteAsync(client);
        // An unreachable database is temporary and nothing was committed, so the client is asked to retry.
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "service_unavailable");
        Assert.Equal("5", Assert.Single(response.Headers.GetValues("Retry-After")));
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(socket, body, StringComparison.Ordinal);
        Assert.DoesNotContain(StrongPassword, body, StringComparison.Ordinal);
        Assert.Equal(0, await api.CountAsync("SELECT count(*) FROM wecan.users WHERE username = $1", username));
        Assert.Empty(api.Sender.Welcomed);

        // The draft is untouched, so the person can retry once the database is reachable.
        Assert.Equal(1, await api.CountAsync("SELECT count(*) FROM wecan.pending_registrations WHERE id = $1", id));
        using var progress = await ProgressAsync(client);
        Assert.Equal("complete", (await ReadObjectAsync(progress))["nextStep"]!.GetValue<string>());
    }
}
