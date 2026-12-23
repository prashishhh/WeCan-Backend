using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ProviderLinkApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListSignInMethods: the caller's own password and linked providers, with the right scope only.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListSignInMethodsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new GoogleSignInApi();
        var (email, _, person) = await LinkedAccountAsync(api);
        using var client = await ManagerAsync(api, email);

        using var response = await client.GetAsync(new Uri(Route, UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString(), StringComparison.Ordinal);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"password":true,"providers":["google"]}"""),
            JsonNode.Parse(body)));
        // Neither the provider's identifier nor the address is returned.
        Assert.DoesNotContain(person.Subject, body, StringComparison.Ordinal);
        Assert.DoesNotContain("@", body, StringComparison.Ordinal);

        // An account with no link lists only its password.
        var (plain, _) = await PasswordAccountAsync(api);
        using var plainClient = await ManagerAsync(api, plain);
        using var plainResponse = await plainClient.GetAsync(new Uri(Route, UriKind.Relative));
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"password":true,"providers":[]}"""),
            JsonNode.Parse(await plainResponse.Content.ReadAsStringAsync())));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new GoogleSignInApi();
        var (email, userId, _) = await LinkedAccountAsync(api);

        // No token.
        using var anonymous = api.Registration.Host.CreateClient();
        using var unauthenticated = await anonymous.GetAsync(new Uri(Route, UriKind.Relative));
        Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);

        // A WeCan token without the scope.
        using var reader = await ManagerAsync(api, email, "profile:read offline_access");
        using var unscoped = await reader.GetAsync(new Uri(Route, UriKind.Relative));
        Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);

        // A suspended account.
        using var manager = await ManagerAsync(api, email);
        await RegistrationCompletionApi.OwnerExecuteAsync(
            $"UPDATE wecan.users SET status = 2 WHERE id = '{userId:D}'");
        using var suspended = await manager.GetAsync(new Uri(Route, UriKind.Relative));
        Assert.Equal(HttpStatusCode.Forbidden, suspended.StatusCode);
    }
}
