using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Registration;
using WeCan.Application.RateLimiting;
using WeCan.Infrastructure;
using Xunit;
using static WeCan.Api.IntegrationTests.RegistrationApi;

namespace WeCan.Api.IntegrationTests;

public sealed class SharedRateLimitTests
{
    private const string Installation = "X-Installation-Id";

    [Fact]
    public async Task ServersShareOneCountPerAddressAsync()
    {
        var address = NewAddressFor();
        await using var first = new RegistrationApi(address);
        await using var second = new RegistrationApi(address);
        using var one = first.Host.CreateClient();
        using var two = second.Host.CreateClient();

        // Each server alone stays under its own limit of 30; together they reach the shared one.
        for (var request = 0; request < 30; request++)
        {
            using var accepted = await StartAsync(request < 20 ? one : two, NewAddress());
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        using var limited = await StartAsync(two, NewAddress());
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.True(int.Parse(limited.Headers.RetryAfter!.ToString(), System.Globalization.CultureInfo.InvariantCulture) > 0);
        Assert.Equal(30, first.Sender.Sent.Count + second.Sender.Sent.Count);

        // Resend shares the send budget, so it cannot be used to go around the limit.
        using var resend = await ResendAsync(one, Guid.NewGuid());
        await AssertProblemAsync(resend, HttpStatusCode.TooManyRequests, "rate_limited");
    }

    [Fact]
    public async Task InstallationIdAddsALimitWithoutReplacingTheAddressLimitAsync()
    {
        await using var api = new RegistrationApi();
        using var client = api.Host.CreateClient();
        var installation = Guid.NewGuid().ToString("D");
        for (var request = 0; request < 10; request++)
        {
            using var accepted = await StartWithAsync(client, installation);
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        using var limited = await StartWithAsync(client, installation);
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");

        // The id is only an abuse signal: another id or no id is still served, within the address limit.
        using var other = await StartWithAsync(client, Guid.NewGuid().ToString("D"));
        Assert.Equal(HttpStatusCode.Accepted, other.StatusCode);
        using var none = await StartWithAsync(client, null);
        Assert.Equal(HttpStatusCode.Accepted, none.StatusCode);

        foreach (var malformed in new[] { "not-an-id", Guid.Empty.ToString("D"), Guid.NewGuid().ToString("N"),
            "{" + Guid.NewGuid() + "}" })
        {
            using var rejected = await StartWithAsync(client, malformed);
            await AssertProblemAsync(rejected, HttpStatusCode.BadRequest, "invalid_input");
        }

        Assert.Equal(12, api.Sender.Sent.Count);
    }

    [Fact]
    public async Task ForwardedAddressesCountOnlyFromTrustedProxiesAsync()
    {
        var proxy = NewAddressFor();

        // Without configuration no proxy is trusted: a client cannot pick a new address for every request.
        await using (var direct = new RegistrationApi(proxy))
        {
            using var client = direct.Host.CreateClient();
            Assert.Equal(61, await FirstLimitedAsync(client, 61));
        }

        await using var trusted = new RegistrationApi(proxy,
            ("ForwardedHeaders:KnownProxies", proxy.ToString()));
        using var behindProxy = trusted.Host.CreateClient();
        Assert.Null(await FirstLimitedAsync(behindProxy, 61));
    }

    [Fact]
    public async Task WindowRestartsAfterItEndsAsync()
    {
        await using var provider = new ServiceCollection()
            .AddRegistration(Environment.GetEnvironmentVariable("WECAN_TEST_REGISTRATION")!,
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)))
            .AddSharedRateLimits(Environment.GetEnvironmentVariable("WECAN_TEST_LIMITS")!)
            .BuildServiceProvider(validateScopes: true);
        await using var scope = provider.CreateAsyncScope();
        var limits = scope.ServiceProvider.GetRequiredService<ISharedRateLimits>();
        var limit = new SharedLimit("test-window", 2, TimeSpan.FromSeconds(1));
        var partition = Guid.NewGuid().ToString();
        Assert.Null(await limits.TryAcquireAsync(limit, partition, CancellationToken.None));
        Assert.Null(await limits.TryAcquireAsync(limit, partition, CancellationToken.None));
        var wait = await limits.TryAcquireAsync(limit, partition, CancellationToken.None);
        Assert.NotNull(wait);
        Assert.InRange(wait.Value, TimeSpan.Zero, TimeSpan.FromSeconds(1));
        Assert.Null(await limits.TryAcquireAsync(limit, Guid.NewGuid().ToString(), CancellationToken.None));

        await Task.Delay(TimeSpan.FromSeconds(1.2));
        Assert.Null(await limits.TryAcquireAsync(limit, partition, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => limits.TryAcquireAsync(
            limit with { Window = TimeSpan.FromDays(2) }, partition, CancellationToken.None));
    }

    private static IPAddress NewAddressFor() => new(RandomNumberGenerator.GetBytes(16));

    private static async Task<HttpResponseMessage> StartWithAsync(HttpClient client, string? installation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(StartRoute, UriKind.Relative))
        {
            Content = new StringContent(new JsonObject { ["method"] = "email", ["email"] = NewAddress() }.ToJsonString(),
                System.Text.Encoding.UTF8, "application/json")
        };
        if (installation is not null)
        {
            request.Headers.Add(Installation, installation);
        }

        return await client.SendAsync(request);
    }

    // Sends code checks, each claiming a different client address, and returns the number of the first refused one.
    private static async Task<int?> FirstLimitedAsync(HttpClient client, int requests)
    {
        for (var request = 1; request <= requests; request++)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, new Uri(VerifyRoute, UriKind.Relative))
            {
                Content = new StringContent(new JsonObject
                {
                    ["registrationId"] = Guid.NewGuid(),
                    ["otp"] = "000000"
                }.ToJsonString(), System.Text.Encoding.UTF8, "application/json")
            };
            message.Headers.Add("X-Forwarded-For", new IPAddress(RandomNumberGenerator.GetBytes(4)).ToString());
            using var response = await client.SendAsync(message);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return request;
            }
        }

        return null;
    }
}
