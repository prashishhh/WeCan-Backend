using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace WeCan.Api.IntegrationTests;

public sealed class GetCurrentUserTests : IAsyncDisposable
{
    private const string Issuer = "https://identity.example.invalid";
    private const string Route = "/api/v1/users/me";
    private readonly SymmetricSecurityKey key = new(RandomNumberGenerator.GetBytes(32));
    private readonly WebApplicationFactory<Program> root = ApiPolicyTests.CreateHost();
    private readonly WebApplicationFactory<Program> host;

    public GetCurrentUserTests()
    {
        var metadata = new OpenIdConnectConfiguration { Issuer = Issuer };
        metadata.SigningKeys.Add(key);
        host = root.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme,
                options => options.Configuration = metadata)));
    }

    public async ValueTask DisposeAsync()
    {
        await host.DisposeAsync();
        await root.DisposeAsync();
    }

    private HttpClient Client(string? subject, string scope = "other profile:read", string type = "at+jwt",
        WebApplicationFactory<Program>? server = null)
    {
        var client = (server ?? host).CreateClient();
        var claims = new List<Claim> { new("scope", scope), new("email", "private@example.invalid") };
        if (subject != null)
        {
            claims.Add(new Claim("sub", subject));
        }

        var token = new JwtSecurityToken(Issuer, "wecan-tests", claims, expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        token.Header["typ"] = type;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            new JwtSecurityTokenHandler().WriteToken(token));
        return client;
    }

    [Fact]
    public async Task ValidAccountTokenCannotAuthorizeDraftOperationsAsync()
    {
        using var client = Client("alice", "profile:read registration:edit");
        using var profile = await client.GetAsync(new Uri(Route, UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);
        using var details = await RegistrationProfileApi.PutAsync(client, RegistrationProfileApi.Details,
            RegistrationProfileApi.ValidDetails);
        using var availability = await RegistrationProfileApi.CheckAsync(client, "sample");
        using var suggestions = await RegistrationProfileApi.SuggestAsync(client);
        using var selection = await RegistrationProfileApi.PutAsync(client, RegistrationProfileApi.Selection,
            """{"username":"sample"}""");
        using var progress = await RegistrationProfileApi.ProgressAsync(client);
        foreach (var response in new[] { details, availability, suggestions, selection, progress })
        {
            await RegistrationProfileApi.AssertChallengeAsync(response);
        }
    }

    [Fact]
    public async Task SuccessAsync()
    {
        using var alice = Client("alice");
        using var bob = Client("bob");
        alice.DefaultRequestHeaders.Add("X-User-Id", "bob");
        using var first = await alice.GetAsync(new Uri(Route + "?subject=bob&userId=2", UriKind.Relative));
        using var second = await bob.GetAsync(new Uri(Route, UriKind.Relative));
        await AssertProfileAsync(first, "Alice", 1);
        await AssertProfileAsync(second, "Bob", 2);
    }

    private static async Task AssertProfileAsync(HttpResponseMessage response, string name, int id)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var profile = JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        Assert.Equal(2, profile.Count);
        Assert.Equal($"00000000-0000-0000-0000-{id:D12}", profile["id"]!.GetValue<string>());
        Assert.Equal(name, profile["displayName"]!.GetValue<string>());
    }

    [Fact]
    public async Task DatabaseFailureIsSanitizedAsync()
    {
        var socket = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        await using var offline = host.WithWebHostBuilder(builder => builder.UseSetting("ConnectionStrings:WeCan",
            $"Host={socket};Database=postgres;Username=wecan_reader;Timeout=1"));
        using var client = Client("alice", server: offline);
        using var response = await client.GetAsync(new Uri(Route, UriKind.Relative));
        // An unreachable database is temporary: the client is asked to retry, and nothing reveals why.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("5", Assert.Single(response.Headers.GetValues("Retry-After")));
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal("service_unavailable", JsonNode.Parse(body)!["code"]!.GetValue<string>());
        Assert.DoesNotContain(socket, body, StringComparison.Ordinal);
        Assert.DoesNotContain("Npgsql", body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("anonymous", "profile:read", "at+jwt", 401, "unauthenticated")]
    [InlineData("alice", "profile:read", "JWT", 401, "unauthenticated")]
    [InlineData("alice", "profile:read:any", "at+jwt", 403, "forbidden")]
    [InlineData(null, "profile:read", "at+jwt", 403, "forbidden")]
    [InlineData("paused", "profile:read", "at+jwt", 403, "forbidden")]
    [InlineData("foreign", "profile:read", "at+jwt", 404, "not_found")]
    [InlineData("ALICE", "profile:read", "at+jwt", 404, "not_found")]
    [InlineData("absent", "profile:read", "at+jwt", 404, "not_found")]
    public async Task DeniedAsync(string? subject, string scope, string type, int status, string code)
    {
        using var client = subject == "anonymous" ? host.CreateClient() : Client(subject, scope, type);
        using var response = await client.GetAsync(new Uri(Route, UriKind.Relative));
        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        var problem = JsonNode.Parse(body)!;
        Assert.Equal(code, problem["code"]!.GetValue<string>());
        Assert.NotNull(problem["traceId"]);
        Assert.DoesNotContain("Private", body, StringComparison.Ordinal);
        Assert.DoesNotContain("displayName", body, StringComparison.Ordinal);
    }
}
