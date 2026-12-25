using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using WeCan.Application.Features.Registration.Delivery;
using Xunit;

namespace WeCan.Api.IntegrationTests;

public sealed class ApiPolicyTests
{
    // Each entry needs review under decision 0003, a rate limit and negative tests.
    private static readonly string[] ReviewedAnonymousOperations =
    [
        "AcceptStaffInvitation", "CompleteAppleSignIn", "CompleteGoogleSignIn", "CompletePasswordReset",
        "DeleteAccountOnPage", "GetSignInPage", "KeepAccountOnPage", "OpenAccountPage", "OpenStaffInvitation",
        "OpenStoredPhoto", "ProveAccount", "ReceiveAppleNotification", "RedeemRegistrationHandoff",
        "ResendRegistrationOtp", "SendAccountCode", "SendAppeal", "SignIn", "SignInStaff", "StartPasswordReset",
        "StartRegistration", "VerifyAccountCode", "VerifyPasswordResetOtp", "VerifyRegistrationOtp"
    ];

    // One key per test run, like one key shared by every production server, so limits counted through the
    // database match across test hosts.
    private static readonly string VerificationKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// The production configuration on the disposable database. The test server reports no client address, so each
    /// host gets its own (or the one given), which keeps the limits shared through the database apart between tests.
    /// </summary>
    internal static WebApplicationFactory<Program> CreateHost(IPAddress? clientAddress = null)
    {
        var address = clientAddress ?? new IPAddress(RandomNumberGenerator.GetBytes(16));
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new ClientAddress(address)))
            .UseEnvironment("Production")
            .UseSetting("ConnectionStrings:WeCan", Environment.GetEnvironmentVariable("WECAN_TEST_DATABASE")
                ?? throw new InvalidOperationException("Run bash tools/check.sh to create an isolated database."))
            .UseSetting("ConnectionStrings:WeCanRegistration", Environment.GetEnvironmentVariable("WECAN_TEST_REGISTRATION")
                ?? throw new InvalidOperationException("Run bash tools/check.sh to create an isolated database."))
            .UseSetting("ConnectionStrings:WeCanAccounts", Environment.GetEnvironmentVariable("WECAN_TEST_ACCOUNTS")
                ?? throw new InvalidOperationException("Run bash tools/check.sh to create an isolated database."))
            .UseSetting("ConnectionStrings:WeCanCleanup", Environment.GetEnvironmentVariable("WECAN_TEST_CLEANUP")
                ?? throw new InvalidOperationException("Run bash tools/check.sh to create an isolated database."))
            .UseSetting("ConnectionStrings:WeCanLimits", Environment.GetEnvironmentVariable("WECAN_TEST_LIMITS")
                ?? throw new InvalidOperationException("Run bash tools/check.sh to create an isolated database."))
            .UseSetting("RegistrationCleanup:Enabled", "false")
            .UseSetting("Identity:PasswordBlocklistPath", Environment.GetEnvironmentVariable("WECAN_TEST_BLOCKLIST")
                ?? throw new InvalidOperationException("Run bash tools/check.sh to create an isolated database."))
            .UseSetting("Registration:VerificationKey", VerificationKey)
            .UseSetting("Authentication:Authority", "https://identity.example.invalid")
            .UseSetting("Authentication:Audience", "wecan-tests"));
    }

    /// <summary>Gives requests without a connection address a fixed one, as a real server always has.</summary>
    private sealed class ClientAddress(IPAddress address) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress ??= address;
                return nextMiddleware(context);
            });
            next(app);
        };
    }

    [Fact]
    public async Task MissingAudienceStopsStartupAsync()
    {
        await using var host = CreateHost();
        await using var invalid = host.WithWebHostBuilder(builder =>
            builder.UseSetting("Authentication:Audience", string.Empty));
        Assert.Throws<OptionsValidationException>(() => invalid.Services);
    }

    [Theory]
    [InlineData("ForwardedHeaders:KnownProxies", "not-an-address")]
    [InlineData("ForwardedHeaders:KnownNetworks", "10.0.0.0/99")]
    [InlineData("ForwardedHeaders:ForwardLimit", "0")]
    [InlineData("ForwardedHeaders:ForwardLimit", "6")]
    public async Task InvalidProxyTrustStopsStartupAsync(string key, string value)
    {
        await using var host = CreateHost();
        await using var invalid = host.WithWebHostBuilder(builder => builder
            .UseSetting("ForwardedHeaders:KnownProxies", "192.0.2.1").UseSetting(key, value));
        Assert.ThrowsAny<InvalidOperationException>(() => invalid.CreateClient());
    }

    [Theory]
    [InlineData("")]
    [InlineData("c2hvcnQ=")]
    [InlineData("not base64")]
    public async Task WeakVerificationKeyStopsStartupAsync(string key)
    {
        await using var host = CreateHost();
        await using var invalid = host.WithWebHostBuilder(builder =>
            builder.UseSetting("Registration:VerificationKey", key));
        Assert.Throws<InvalidOperationException>(() => invalid.Services);
    }

    [Fact]
    public async Task ResendIsRefusedInProductionAsync()
    {
        await using var host = CreateHost();
        await using var invalid = host.WithWebHostBuilder(builder => builder
            .UseSetting("Resend:ApiKey", "re_synthetic").UseSetting("Resend:From", "sender@example.invalid"));
        Assert.Throws<InvalidOperationException>(() => invalid.Services);
    }

    [Fact]
    public async Task ResendNeedsASenderAddressAsync()
    {
        await using var host = CreateHost();
        await using var invalid = host.WithWebHostBuilder(builder => builder.UseEnvironment("Development")
            .UseSetting("Resend:ApiKey", "re_synthetic"));
        Assert.Throws<InvalidOperationException>(() => invalid.Services);
    }

    [Theory]
    [InlineData(null, "UnavailableVerificationCodeSender")]
    [InlineData("re_synthetic", "ResendVerificationCodeSender")]
    public async Task EmailSenderFollowsConfigurationAsync(string? key, string expected)
    {
        await using var host = CreateHost();
        await using var configured = host.WithWebHostBuilder(builder => builder.UseEnvironment("Development")
            .UseSetting("Resend:ApiKey", key).UseSetting("Resend:From", "sender@example.invalid"));
        Assert.Equal(expected, configured.Services
            .GetRequiredService<IVerificationCodeSender>()
            .GetType().Name);
    }

    [Theory]
    [InlineData("valid", HttpStatusCode.NotFound)]
    [InlineData("issuer", HttpStatusCode.Unauthorized)]
    [InlineData("audience", HttpStatusCode.Unauthorized)]
    [InlineData("expired", HttpStatusCode.Unauthorized)]
    [InlineData("signature", HttpStatusCode.Unauthorized)]
    public async Task BearerValidationProtectsUnmappedRequestsAsync(string scenario, HttpStatusCode expected)
    {
        const string issuer = "https://identity.example.invalid";
        var key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32));
        var metadata = new OpenIdConnectConfiguration { Issuer = issuer };
        metadata.SigningKeys.Add(key);
        await using var host = CreateHost();
        await using var isolated = host.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme,
                options => options.Configuration = metadata)));

        var signingKey = scenario == "signature" ? new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)) : key;
        var token = new JwtSecurityToken(
            issuer: scenario == "issuer" ? "https://other.example.invalid" : issuer,
            audience: scenario == "audience" ? "other-api" : "wecan-tests",
            expires: DateTime.UtcNow.AddHours(scenario == "expired" ? -1 : 1),
            signingCredentials: new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256));
        token.Header["typ"] = "at+jwt";
        using var client = isolated.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            new JwtSecurityTokenHandler().WriteToken(token));
        // Only a valid token reaches the missing resource and returns 404.
        using var response = await client.GetAsync(new Uri("/unmapped-probe", UriKind.Relative));
        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task AnonymousRequestsAreChallengedAsync()
    {
        await using var host = CreateHost();
        using var client = host.CreateClient();
        using var response = await client.GetAsync(new Uri("/unmapped-probe", UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains(response.Headers.WwwAuthenticate, header => header.Scheme == "Bearer");
    }

    [Fact]
    public async Task NoUnreviewedAnonymousRoutesAsync()
    {
        await using var host = CreateHost();
        var anonymous = host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() != null).ToArray();
        Assert.Equal(ReviewedAnonymousOperations.Order(StringComparer.Ordinal), anonymous
            .Select(endpoint => endpoint.Metadata.GetMetadata<ControllerActionDescriptor>()?.AttributeRouteInfo?.Name)
            .Order(StringComparer.Ordinal));
        Assert.All(anonymous, endpoint =>
        {
            Assert.False(string.IsNullOrWhiteSpace(endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName));
            Assert.Empty(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>());
        });
    }

    [Fact]
    public async Task EachRouteHasAPolicyAndApplicationHandlerAsync()
    {
        await using var host = CreateHost();
        var routes = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToArray();
        Assert.NotEmpty(routes);
        var policies = host.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var operations = new HashSet<string>(StringComparer.Ordinal);
        foreach (var route in routes)
        {
            var action = route.Metadata.GetMetadata<ControllerActionDescriptor>();
            Assert.NotNull(action);
            var operation = action.AttributeRouteInfo?.Name;
            Assert.False(string.IsNullOrWhiteSpace(operation));
            Assert.True(operations.Add(operation), $"Duplicate operation {operation}");
            if (route.Metadata.GetMetadata<IAllowAnonymous>() != null)
            {
                // Checked by NoUnreviewedAnonymousRoutesAsync: reviewed and rate limited instead.
                Assert.Contains(operation, ReviewedAnonymousOperations);
            }
            else
            {
                var policy = route.Metadata.GetOrderedMetadata<IAuthorizeData>()
                    .Select(item => item.Policy).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name));
                Assert.NotNull(policy);
                Assert.NotNull(await policies.GetPolicyAsync(policy));
            }

            var parameters = Assert.Single(action.ControllerTypeInfo.GetConstructors()).GetParameters();
            Assert.Contains(parameters, p => p.ParameterType.Assembly.GetName().Name == "WeCan.Application"
                && p.ParameterType.Name == operation + "Handler");
            Assert.All(parameters, p => Assert.Equal("WeCan.Application", p.ParameterType.Assembly.GetName().Name));
            Assert.Equal(typeof(CancellationToken), action.MethodInfo.GetParameters().Last().ParameterType);
            if (action.Parameters.Any(p => p.BindingInfo?.BindingSource == BindingSource.Body
                    || p.BindingInfo?.BindingSource == BindingSource.Form))
            {
                Assert.True(route.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize < 32 * 1024 * 1024,
                    $"{operation} reads a body without a limit for its size.");
            }
        }

        var baseline = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "openapi.json")))!;
        var documented = baseline["paths"]!.AsObject().SelectMany(path => path.Value!.AsObject())
            .Select(method => method.Value!["operationId"]!.GetValue<string>());
        Assert.True(operations.SetEquals(documented), "Every route must be in the approved OpenAPI contract.");
    }

    [Fact]
    public async Task OpenApiMatchesReviewedContractAsync()
    {
        await using var host = CreateHost();
        using var scope = host.Services.CreateScope();
        var provider = scope.ServiceProvider.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
        var document = await provider.GetOpenApiDocumentAsync(CancellationToken.None);
        var actual = JsonNode.Parse(await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1));
        var path = Path.Combine(AppContext.BaseDirectory, "openapi.json");
        var expected = JsonNode.Parse(await File.ReadAllTextAsync(path));
        Assert.True(JsonNode.DeepEquals(expected, actual), $"Review the new OpenAPI document:\n{actual}");
    }
}
