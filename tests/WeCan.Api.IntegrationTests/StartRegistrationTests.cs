using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using WeCan.Application.Features.Registration.StartRegistration;
using Xunit;

namespace WeCan.Api.IntegrationTests;

public sealed class StartRegistrationTests : IAsyncDisposable
{
    private const string Route = "/api/v1/registration/start";
    private readonly RecordingSender sender = new();
    private readonly ManualClock clock = new(new DateTimeOffset(2027, 1, 1, 10, 0, 0, TimeSpan.Zero));
    private readonly WebApplicationFactory<Program> root = ApiPolicyTests.CreateHost();
    private readonly WebApplicationFactory<Program> host;
    private readonly NpgsqlDataSource database = NpgsqlDataSource.Create(
        Environment.GetEnvironmentVariable("WECAN_TEST_WRITER")!);

    public StartRegistrationTests()
    {
        host = root.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IVerificationCodeSender>(sender);
            services.AddSingleton<TimeProvider>(clock);
        }));
    }

    public async ValueTask DisposeAsync()
    {
        await host.DisposeAsync();
        await root.DisposeAsync();
        await database.DisposeAsync();
    }

    private sealed class RecordingSender : IVerificationCodeSender
    {
        public ConcurrentQueue<(string Email, string Code)> Sent { get; } = new();
        public bool Available { get; set; } = true;

        public Task<bool> SendRegistrationCodeAsync(string email, string code, TimeSpan expiresIn,
            CancellationToken cancellationToken)
        {
            Assert.Equal(TimeSpan.FromMinutes(5), expiresIn);
            if (Available)
            {
                Sent.Enqueue((email, code));
            }

            return Task.FromResult(Available);
        }
    }

    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset now = start;
        public void Advance(TimeSpan by) => now += by;
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static string NewAddress(string prefix = "Person") => $"{prefix}.{Guid.NewGuid():N}@Example.COM";

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string json) =>
        client.PostAsync(new Uri(Route, UriKind.Relative), new StringContent(json, Encoding.UTF8, "application/json"));

    private static Task<HttpResponseMessage> StartAsync(HttpClient client, string email) =>
        PostAsync(client, new JsonObject { ["method"] = "email", ["email"] = email }.ToJsonString());

    private async Task<long> CountAsync(string sql, params object[] values)
    {
        await using var command = database.CreateCommand(sql);
        foreach (var value in values)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }

        return (long)(await command.ExecuteScalarAsync())!;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal(code, problem["code"]!.GetValue<string>());
        Assert.NotNull(problem["traceId"]);
        Assert.Null(problem["errors"]);
    }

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
    public async Task PhoneIsUnavailableUntilWhatsAppDeliveryExistsAsync()
    {
        using var client = host.CreateClient();
        using var response = await PostAsync(client, """{"method":"phone","phoneNumber":"+9779800000000"}""");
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
        await AssertProblemAsync(response, HttpStatusCode.InternalServerError, "server_error");
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(socket, body, StringComparison.Ordinal);
        Assert.DoesNotContain("Npgsql", body, StringComparison.Ordinal);
        Assert.Empty(sender.Sent);
    }
}
