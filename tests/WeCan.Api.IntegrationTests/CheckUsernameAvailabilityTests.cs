using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.AuthenticateRegistration;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationApi;
using static WeCan.Api.IntegrationTests.RegistrationProfileApi;

namespace WeCan.Api.IntegrationTests;

public sealed class CheckUsernameAvailabilityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        await WithDetailsAsync(api, client);
        await api.ExecuteAsync("INSERT INTO wecan.username_holds VALUES ('check.handle', $1)",
            api.Clock.GetUtcNow().AddMinutes(1));
        foreach (var available in new[] { false, true })
        {
            using var response = await CheckAsync(client, " Check.Handle ");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.True(JsonNode.DeepEquals(new JsonObject { ["username"] = "check.handle", ["available"] = available },
                await ReadObjectAsync(response)));
            api.Clock.Advance(TimeSpan.FromMinutes(1));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        using var missing = await CheckAsync(client, "alice");
        await AssertChallengeAsync(missing);
        await AuthenticateAsync(api, client);
        using var early = await CheckAsync(client, "alice");
        await AssertProblemAsync(early, HttpStatusCode.Conflict, "step_required");
        using var invalid = await CheckAsync(client, "Admin");
        await AssertProblemAsync(invalid, HttpStatusCode.BadRequest, "invalid_input");
        api.Clock.Advance(TimeSpan.FromMinutes(30));
        using var expired = await CheckAsync(client, "alice");
        await AssertChallengeAsync(expired);
    }

    private sealed class UnknownTokens : IRegistrationTokens
    {
        public int Lookups { get; private set; }

        public Task<RegistrationAccess?> FindAsync(byte[] verifier, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Lookups++;
            return Task.FromResult<RegistrationAccess?>(null);
        }
    }

    [Fact]
    public async Task AddressLimitStopsUnknownCredentialsBeforeAnotherLookupAsync()
    {
        await using var api = new RegistrationApi();
        var tokens = new UnknownTokens();
        await using var host = api.Host.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IRegistrationTokens>(tokens)));
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new string('x', 43));
        for (var count = 0; count < 600; count++)
        {
            using var denied = await CheckAsync(client, "sample");
            Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        }

        using var limited = await SuggestAsync(client);
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal(600, tokens.Lookups);
    }

    [Fact]
    public async Task ProbeLimitIsSharedAcrossStepsButIsolatedByDraftAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        await WithDetailsAsync(api, client);
        for (var count = 1; count < 60; count++)
        {
            using var check = await CheckAsync(client, "sample");
            Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        }

        using var limited = await SuggestAsync(client);
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.NotNull(limited.Headers.RetryAfter);
        using var other = api.Host.CreateClient();
        await WithDetailsAsync(api, other);
        using var independent = await SuggestAsync(other);
        Assert.Equal(HttpStatusCode.OK, independent.StatusCode);
    }
}
