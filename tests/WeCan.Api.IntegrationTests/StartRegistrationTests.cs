using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.StartRegistration;
using Xunit;

namespace WeCan.Api.IntegrationTests;

public sealed class StartRegistrationTests : IAsyncDisposable
{
    private readonly RegistrationApi api = new();
    private readonly RegistrationApi.RecordingSender sender;
    private readonly RegistrationApi.ManualClock clock;
    private readonly WebApplicationFactory<Program> host;
    private readonly WebApplicationFactory<Program> root;

    public StartRegistrationTests()
    {
        sender = api.Sender;
        clock = api.Clock;
        host = api.Host;
        root = api.Root;
    }

    public ValueTask DisposeAsync() => api.DisposeAsync();

    private static string NewAddress(string prefix = "Person") => RegistrationApi.NewAddress(prefix);

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string json) =>
        RegistrationApi.PostAsync(client, RegistrationApi.StartRoute, json);

    private static Task<HttpResponseMessage> StartAsync(HttpClient client, string email, string? key = null) =>
        RegistrationApi.StartAsync(client, email, key);

    private Task<long> CountAsync(string sql, params object[] values) => api.CountAsync(sql, values);

    private static Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code) =>
        RegistrationApi.AssertProblemAsync(response, status, code);

    [Fact]
    public async Task SuccessAsync()
    {
        var address = NewAddress();
        var delivery = address.Replace("Example.COM", "example.com", StringComparison.Ordinal);
        using var client = host.CreateClient();
        using var response = await StartAsync(client, $"  {address} ");

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        Assert.Equal(6, body.Count);
        var id = Guid.Parse(body["registrationId"]!.GetValue<string>());
        Assert.Equal("P***@example.com", body["maskedDestination"]!.GetValue<string>());
        Assert.Equal("email", body["deliveryChannel"]!.GetValue<string>());
        Assert.Equal("verifyOtp", body["nextStep"]!.GetValue<string>());
        Assert.Equal(300, body["otpExpiresInSeconds"]!.GetValue<int>());
        Assert.Equal(60, body["resendAvailableInSeconds"]!.GetValue<int>());

        var (email, code) = Assert.Single(sender.Sent);
        Assert.Equal(delivery, email);
        Assert.Matches("^[0-9]{6}$", code);
        Assert.DoesNotContain(code, body.ToJsonString(), StringComparison.Ordinal);

        Assert.Equal(1, await CountAsync("""
            SELECT count(*) FROM wecan.pending_registrations
            WHERE id = $1 AND method = 1 AND destination = $2 AND verified_at IS NULL
              AND created_at = $3 AND expires_at = created_at + interval '24 hours'
              AND num_nonnulls(full_name, display_name, date_of_birth, username) = 0
            """, id, delivery, clock.GetUtcNow()));
        Assert.Equal(1, await CountAsync("""
            SELECT count(*) FROM wecan.verification_challenges
            WHERE pending_registration_id = $1 AND purpose = 1 AND user_id IS NULL AND failed_attempts = 0
              AND invalidated_at IS NULL AND expires_at = created_at + interval '5 minutes'
              AND length(code_verifier) = 32 AND length(destination_key) = 32
              AND position(convert_to($2, 'UTF8') IN code_verifier) = 0
            """, id, code));
        Assert.Equal(1, await CountAsync("""
            SELECT count(*) FROM wecan.verification_sends s
            JOIN wecan.verification_challenges c ON c.destination_key = s.destination_key
            WHERE c.pending_registration_id = $1
            """, id));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"method":"email"}""")]
    [InlineData("""{"method":"email","email":null}""")]
    [InlineData("""{"method":"email","email":"not-an-address"}""")]
    [InlineData("""{"method":"email","email":"two@@example.com"}""")]
    [InlineData("""{"method":"email","email":"space d@example.com"}""")]
    [InlineData("""{"method":"email","email":"person@localhost"}""")]
    [InlineData("""{"method":"email","email":"person@example.com","phoneNumber":"+9779800000000"}""")]
    [InlineData("""{"method":"EMAIL","email":"person@example.com"}""")]
    [InlineData("""{"method":"google"}""")]
    [InlineData("""{"method":"email","email":"person@example.com","verified":true}""")]
    [InlineData("""{"method":"email","email":"person@example.com","userId":"00000000-0000-0000-0000-000000000001"}""")]
    [InlineData("not json")]
    [InlineData("")]
    public async Task DeniedAsync(string json)
    {
        using var client = host.CreateClient();
        using var response = await PostAsync(client, json);
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input");
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("example.com", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("not-an-address", body, StringComparison.Ordinal);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task OverlongAddressIsRejectedAsync()
    {
        using var client = host.CreateClient();
        using var response = await StartAsync(client, new string('a', 64) + "@" + new string('b', 190) + ".com");
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input");
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task RepeatStartsLookAlikeAndKeepEarlierDraftsAsync()
    {
        var address = NewAddress();
        using var client = host.CreateClient();
        using var first = await StartAsync(client, address);
        clock.Advance(TimeSpan.FromSeconds(61));
        using var second = await StartAsync(client, address);

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        var one = JsonNode.Parse(await first.Content.ReadAsStringAsync())!.AsObject();
        var two = JsonNode.Parse(await second.Content.ReadAsStringAsync())!.AsObject();
        Assert.NotEqual(one["registrationId"]!.GetValue<string>(), two["registrationId"]!.GetValue<string>());
        one.Remove("registrationId");
        two.Remove("registrationId");
        Assert.True(JsonNode.DeepEquals(one, two));
        Assert.Equal(2, await CountAsync(
            "SELECT count(*) FROM wecan.pending_registrations WHERE destination = $1 AND verified_at IS NULL",
            address.Replace("Example.COM", "example.com", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task DestinationQuotaAppliesToEverySpellingAsync()
    {
        var address = NewAddress();
        using var client = host.CreateClient();
        using (var accepted = await StartAsync(client, address))
        {
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        using (var cooling = await StartAsync(client, address.ToUpperInvariant()))
        {
            await AssertProblemAsync(cooling, HttpStatusCode.TooManyRequests, "rate_limited");
            Assert.Equal("60", cooling.Headers.GetValues("Retry-After").Single());
        }

        for (var sent = 1; sent < 5; sent++)
        {
            clock.Advance(TimeSpan.FromSeconds(61));
            using var accepted = await StartAsync(client, sent % 2 == 0 ? address : address.ToLowerInvariant());
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        clock.Advance(TimeSpan.FromSeconds(61));
        using var limited = await StartAsync(client, address);
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal("3295", limited.Headers.GetValues("Retry-After").Single());
        Assert.Equal(5, sender.Sent.Count);
    }

    [Fact]
    public async Task ConcurrentStartsSendOneCodeAsync()
    {
        var address = NewAddress();
        using var client = host.CreateClient();
        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => StartAsync(client, address)));
        try
        {
            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Accepted);
            Assert.All(responses.Where(response => response.StatusCode != HttpStatusCode.Accepted),
                response => Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode));
            Assert.Single(sender.Sent);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task DeliveryFailureIsReportedAndCountedAsync()
    {
        var address = NewAddress();
        sender.Available = false;
        using var client = host.CreateClient();
        using var failed = await StartAsync(client, address);
        await AssertProblemAsync(failed, HttpStatusCode.ServiceUnavailable, "delivery_unavailable");
        sender.Available = true;
        using var retry = await StartAsync(client, address);
        await AssertProblemAsync(retry, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task PhoneWithoutWhatsAppIsUnavailableAsync()
    {
        // The production configuration without a WhatsApp access token: the draft counts, nothing is sent.
        using var client = root.CreateClient();
        using var response = await RegistrationApi.StartPhoneAsync(client, RegistrationApi.NewPhone());
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "delivery_unavailable");
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task DefaultSenderNeverClaimsDeliveryAsync()
    {
        using var client = root.CreateClient();
        using var response = await StartAsync(client, NewAddress());
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "delivery_unavailable");
    }

    [Fact]
    public async Task ClientAddressLimitStopsBulkStartsAsync()
    {
        using var client = host.CreateClient();
        for (var attempt = 0; attempt < 30; attempt++)
        {
            using var accepted = await StartAsync(client, NewAddress());
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        using var limited = await StartAsync(client, NewAddress());
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.Equal(30, sender.Sent.Count);
    }

    [Fact]
    public async Task DatabaseFailureIsSanitizedAsync()
    {
        var socket = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        await using var offline = host.WithWebHostBuilder(builder => builder.UseSetting(
            "ConnectionStrings:WeCanRegistration", $"Host={socket};Database=postgres;Username=wecan_registration;Timeout=1"));
        using var client = offline.CreateClient();
        using var response = await StartAsync(client, NewAddress());
        // An unreachable database is temporary and nothing was committed, so the client is asked to retry.
        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "service_unavailable");
        Assert.Equal("5", Assert.Single(response.Headers.GetValues("Retry-After")));
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(socket, body, StringComparison.Ordinal);
        Assert.DoesNotContain("Npgsql", body, StringComparison.Ordinal);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task RetryWithTheSameKeyReplaysTheFirstResponseAsync()
    {
        var address = NewAddress();
        using var client = host.CreateClient();
        using var first = await StartAsync(client, address, "3f2b8c1e-5a7d-4e2f-9b1c-0d6e8f4a2b7c");
        clock.Advance(TimeSpan.FromSeconds(20));
        using var retry = await StartAsync(client, address.ToLowerInvariant(), "3f2b8c1e-5a7d-4e2f-9b1c-0d6e8f4a2b7c");

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, retry.StatusCode);
        var one = await RegistrationApi.ReadObjectAsync(first);
        var two = await RegistrationApi.ReadObjectAsync(retry);
        Assert.Equal(one["registrationId"]!.GetValue<string>(), two["registrationId"]!.GetValue<string>());
        Assert.Equal(280, two["otpExpiresInSeconds"]!.GetValue<int>());
        Assert.Equal(40, two["resendAvailableInSeconds"]!.GetValue<int>());
        Assert.Single(sender.Sent);
        Assert.Equal(1, await CountAsync("""
            SELECT count(*) FROM wecan.registration_idempotency
            WHERE registration_id = $1 AND length(key_verifier) = 32 AND masked_destination = 'P***@example.com'
            """, Guid.Parse(one["registrationId"]!.GetValue<string>())));
    }

    [Fact]
    public async Task KeyReusedForAnotherAddressIsRefusedAsync()
    {
        var key = Guid.NewGuid().ToString();
        using var client = host.CreateClient();
        using var first = await StartAsync(client, NewAddress(), key);
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        using var reused = await StartAsync(client, NewAddress(), key);
        await AssertProblemAsync(reused, HttpStatusCode.Conflict, "idempotency_key_reused");
        Assert.Single(sender.Sent);
    }

    [Fact]
    public async Task FailedSendDoesNotKeepTheKeyAsync()
    {
        var key = Guid.NewGuid().ToString();
        var address = NewAddress();
        sender.Available = false;
        using var client = host.CreateClient();
        using var failed = await StartAsync(client, address, key);
        await AssertProblemAsync(failed, HttpStatusCode.ServiceUnavailable, "delivery_unavailable");
        sender.Available = true;
        clock.Advance(TimeSpan.FromSeconds(61));
        using var retry = await StartAsync(client, address, key);
        Assert.Equal(HttpStatusCode.Accepted, retry.StatusCode);
        Assert.Single(sender.Sent);
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("a:b")]
    public async Task MalformedKeyIsRejectedAsync(string key)
    {
        using var client = host.CreateClient();
        using var response = await StartAsync(client, NewAddress(), key);
        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input");
        Assert.Empty(sender.Sent);
    }
}
