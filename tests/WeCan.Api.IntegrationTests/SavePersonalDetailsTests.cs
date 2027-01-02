using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Npgsql;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationApi;
using static WeCan.Api.IntegrationTests.RegistrationProfileApi;

namespace WeCan.Api.IntegrationTests;

public sealed class SavePersonalDetailsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var id = await AuthenticateAsync(api, client);
        using var other = api.Host.CreateClient();
        var otherId = await AuthenticateAsync(api, other);
        client.DefaultRequestHeaders.Add("X-Registration-Id", otherId.ToString());
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var saved = await PutAsync(client, Details, ValidDetails);
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            Assert.True(saved.Headers.CacheControl?.NoStore);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"savedStep":"personalDetails","nextStep":"username"}"""),
                await ReadObjectAsync(saved)));
        }

        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND full_name = 'Éva Smith'
              AND display_name = 'नमस्ते 🌿' AND date_of_birth = DATE '2009-01-01' AND expires_at = $2
            """, id, api.Clock.GetUtcNow().AddDays(1)));
        Assert.Equal(1, await api.CountAsync("""
            SELECT count(*) FROM wecan.pending_registrations WHERE id = $1
              AND num_nonnulls(full_name, display_name, date_of_birth, username) = 0
            """, otherId));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var id = await AuthenticateAsync(api, client);
        foreach (var token in new[] { null, id.ToString(), new string('a', 43), "wrong.purpose.jwt" })
        {
            client.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
            using var denied = await PutAsync(client, Details, ValidDetails);
            await AssertChallengeAsync(denied);
        }

        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND full_name IS NULL", id));
    }

    [Theory]
    [InlineData("""{"fullName":"Private","dateOfBirth":"1990-01-01"}""")]
    [InlineData("""{"fullName":"Private","displayName":"Public","dateOfBirth":"2027-01-02"}""")]
    [InlineData("""{"fullName":"Private","displayName":"Public","dateOfBirth":"2009-02-29"}""")]
    [InlineData("""{"fullName":"Private","displayName":"Public","dateOfBirth":"1990-01-01","verified":true}""")]
    [InlineData("""{"fullName":"Private","displayName":"Public","dateOfBirth":"1990-01-01","registrationId":"other"}""")]
    [InlineData("""{"fullName":"Private","displayName":" ","dateOfBirth":"1990-01-01"}""")]
    public async Task InvalidEditsPreserveTheLastSaveAsync(string json)
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var id = await WithDetailsAsync(api, client);
        using var response = await PutAsync(client, Details, json);
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input");
        Assert.DoesNotContain("Private", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND full_name = 'Éva Smith'", id));
    }

    [Fact]
    public async Task UnderageAttemptEndsWithoutStoringTheBirthdayAsync()
    {
        await using var api = new RegistrationApi();
        api.Clock.FollowRealTime();
        using var client = api.Host.CreateClient();
        var id = await AuthenticateAsync(api, client);
        using var rejected = await PutAsync(client, Details, Underage(api));
        await AssertProblemAsync(rejected, HttpStatusCode.BadRequest, "age_ineligible");
        using var retry = await PutAsync(client, Details, ValidDetails);
        await AssertChallengeAsync(retry);
        Assert.Equal(0, await api.CountAsync("SELECT count(*) FROM wecan.pending_registrations WHERE id = $1", id));
        Assert.Equal(0, await api.CountAsync(
            "SELECT count(*) FROM wecan.registration_tokens WHERE pending_registration_id = $1", id));
        Assert.Equal(0, await api.CountAsync(
            "SELECT count(*) FROM wecan.verification_challenges WHERE pending_registration_id = $1", id));
    }

    [Fact]
    public async Task ClosingASavedDraftPreservesLimitsAndForcesAFreshStartAsync()
    {
        await using var api = new RegistrationApi();
        api.Clock.FollowRealTime();
        using var client = api.Host.CreateClient();
        var email = NewAddress();
        var id = await AuthenticateAsync(api, client, email);
        using var details = await PutAsync(client, Details, ValidDetails);
        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        using var selected = await PutAsync(client, Selection, """{"username":"old.candidate"}""");
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);

        using var rejected = await PutAsync(client, Details, Underage(api));
        await AssertProblemAsync(rejected, HttpStatusCode.BadRequest, "age_ineligible");
        using var stale = await ProgressAsync(client);
        await AssertChallengeAsync(stale);
        Assert.Equal(0, await api.CountAsync("SELECT count(*) FROM wecan.pending_registrations WHERE id = $1", id));
        using var fresh = api.Host.CreateClient();
        using var cooling = await StartAsync(fresh, email);
        await AssertProblemAsync(cooling, HttpStatusCode.TooManyRequests, "rate_limited");
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var (attempt, code) = await api.StartedAsync(fresh, email);
        Assert.NotEqual(id, attempt);
        using var verified = await VerifyAsync(fresh, attempt, code);
        var result = await ReadObjectAsync(verified);
        Assert.Equal("verified", result["status"]!.GetValue<string>());
        Assert.Equal("personalDetails", result["nextStep"]!.GetValue<string>());
        fresh.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            result["registrationToken"]!.GetValue<string>());
        using var progress = await ProgressAsync(fresh);
        var draft = await ReadObjectAsync(progress);
        Assert.Null(draft["fullName"]);
        Assert.Null(draft["dateOfBirth"]);
        Assert.Null(draft["username"]);
    }

    [Fact]
    public async Task ReverificationWaitingForClosureCannotReopenTheDeletedDraftAsync()
    {
        await using var api = new RegistrationApi();
        api.Clock.FollowRealTime();
        using var client = api.Host.CreateClient();
        using var returning = api.Host.CreateClient();
        var email = NewAddress();
        var id = await AuthenticateAsync(api, client, email);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var (attempt, code) = await api.StartedAsync(returning, email);

        await using var owner = new NpgsqlConnection(Environment.GetEnvironmentVariable("WECAN_TEST_WRITER"));
        await owner.OpenAsync();
        await using var transaction = await owner.BeginTransactionAsync();
        await using var hold = new NpgsqlCommand(
            "SELECT id FROM wecan.pending_registrations WHERE id = $1 FOR UPDATE", owner, transaction);
        hold.Parameters.AddWithValue(id);
        Assert.Equal(id, await hold.ExecuteScalarAsync());

        // Queue the close first, then re-verification behind it. A stale unlocked lookup would
        // try to issue a token for the removed row and fail its foreign key constraint.
        var close = PutAsync(client, Details, Underage(api));
        var closingPid = await WaitForBlockedRequestAsync(api, owner.ProcessID);
        var verify = VerifyAsync(returning, attempt, code);
        await WaitForBlockedRequestAsync(api, closingPid);
        await transaction.CommitAsync();

        using var closed = await close;
        await AssertProblemAsync(closed, HttpStatusCode.BadRequest, "age_ineligible");
        using var verified = await verify;
        Assert.Equal(HttpStatusCode.OK, verified.StatusCode);
        Assert.Equal("verified", (await ReadObjectAsync(verified))["status"]!.GetValue<string>());
        Assert.Equal(0, await api.CountAsync("SELECT count(*) FROM wecan.pending_registrations WHERE id = $1", id));
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.registration_tokens WHERE pending_registration_id = $1", attempt));
    }

    /// <summary>The details of somebody who turns 18 tomorrow. The database checks the deadlines with its own clock.</summary>
    private static string Underage(RegistrationApi api) => new JsonObject
    {
        ["fullName"] = "Private",
        ["displayName"] = "Public",
        ["dateOfBirth"] = DateOnly.FromDateTime(api.Clock.GetUtcNow().UtcDateTime).AddYears(-18).AddDays(1)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    }.ToJsonString();

    private static async Task<int> WaitForBlockedRequestAsync(RegistrationApi api, int blocker)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (true)
        {
            var pid = await api.CountAsync(
                "SELECT coalesce(min(pid), 0)::bigint FROM pg_stat_activity WHERE $1 = ANY(pg_blocking_pids(pid))",
                blocker);
            if (pid != 0)
            {
                return checked((int)pid);
            }

            await Task.Delay(10, timeout.Token);
        }
    }

    [Fact]
    public async Task ExpiryWhileWaitingForTheDraftLockPreventsTheWriteAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var id = await AuthenticateAsync(api, client);
        await using var owner = new NpgsqlConnection(Environment.GetEnvironmentVariable("WECAN_TEST_WRITER"));
        await owner.OpenAsync();
        await using var transaction = await owner.BeginTransactionAsync();
        await using var hold = new NpgsqlCommand(
            "SELECT id FROM wecan.pending_registrations WHERE id = $1 FOR UPDATE", owner, transaction);
        hold.Parameters.AddWithValue(id);
        Assert.Equal(id, await hold.ExecuteScalarAsync());

        var pending = PutAsync(client, Details, ValidDetails);
        // Observe the actual blocked transaction rather than assuming the request arrived after a delay.
        await WaitForBlockedRequestAsync(api, owner.ProcessID);

        api.Clock.Advance(TimeSpan.FromMinutes(30));
        await transaction.CommitAsync();
        using var response = await pending;
        await AssertChallengeAsync(response);
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND full_name IS NULL", id));
    }

    [Fact]
    public async Task DraftDeadlineAppliesEvenIfTheTokenOutlivesItAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var id = await AuthenticateAsync(api, client);
        await api.ExecuteAsync("""
            UPDATE wecan.pending_registrations SET created_at = $2 - interval '24 hours', expires_at = $2
            WHERE id = $1
            """, id, api.Clock.GetUtcNow().AddMinutes(1));
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        using var response = await PutAsync(client, Details, ValidDetails);
        await AssertChallengeAsync(response);
    }

    [Fact]
    public async Task ReverificationReplacesTheTokenAndKeepsTheOriginalDraftAsync()
    {
        await using var api = new RegistrationApi();
        using var first = api.Host.CreateClient();
        using var resumed = api.Host.CreateClient();
        var email = NewAddress();
        var id = await AuthenticateAsync(api, first, email);
        api.Clock.Advance(TimeSpan.FromMinutes(2));
        var attempt = await AuthenticateAsync(api, resumed, email);
        Assert.NotEqual(id, attempt);
        using var rejected = await PutAsync(first, Details, ValidDetails);
        await AssertChallengeAsync(rejected);
        using var accepted = await PutAsync(resumed, Details, ValidDetails);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND full_name = 'Éva Smith'", id));
        Assert.Equal(1, await api.CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE id = $1 AND full_name IS NULL", attempt));
        using var profile = await resumed.GetAsync(new Uri("/api/v1/users/me", UriKind.Relative));
        await AssertProblemAsync(profile, HttpStatusCode.Unauthorized, "unauthenticated");
    }
}
