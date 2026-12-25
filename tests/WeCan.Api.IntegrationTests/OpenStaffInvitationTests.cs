using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>OpenStaffInvitation: what the setup page shows, and which invitations work.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class OpenStaffInvitationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (id, email, token) = await InvitedAsync(api, StaffRole.Manager);
        using var browser = Browser(api);
        using var response = await OpenAsync(browser, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var opened = await RegistrationApi.ReadObjectAsync(response);
        Assert.Equal("Test Member", opened["name"]!.GetValue<string>());
        Assert.Equal(email, opened["email"]!.GetValue<string>());
        Assert.Equal("manager", opened["role"]!.GetValue<string>());
        var secret = opened["authenticatorSecret"]!.GetValue<string>();
        Assert.Equal($"otpauth://totp/WeCan%20Staff:{Uri.EscapeDataString(email)}?secret={secret}&issuer=WeCan%20Staff",
            opened["authenticatorAddress"]!.GetValue<string>());
        Assert.Equal(api.Registration.Clock.GetUtcNow() + TimeSpan.FromHours(48),
            opened["expiresAt"]!.GetValue<DateTimeOffset>());

        // Loading the page again keeps a code that was already scanned working.
        using var again = await OpenAsync(browser, token);
        Assert.Equal(secret, (await RegistrationApi.ReadObjectAsync(again))["authenticatorSecret"]!.GetValue<string>());

        // The database holds the secret encrypted.
        var stored = await OwnerScalarAsync<byte[]>(
            "SELECT authenticator_secret FROM wecan.staff_invitations WHERE staff_id = $1", id);
        Assert.Equal(-1, stored.AsSpan().IndexOf(ReadSecret(secret)));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        using var browser = Browser(api);
        var (_, _, token) = await InvitedAsync(api, StaffRole.Staff);
        foreach (var wrong in new[] { "", "short", StaffRules.GenerateToken(), token[..^1] + (token[^1] == 'A' ? 'E' : 'A') })
        {
            using var refused = await OpenAsync(browser, wrong);
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_or_expired_invitation");
        }

        api.Registration.Clock.Advance(StaffRules.InvitationLifetime);
        using var expired = await OpenAsync(browser, token);
        await AssertProblemAsync(expired, HttpStatusCode.BadRequest, "invalid_or_expired_invitation");
    }

    [Fact]
    public async Task OneNetworkCannotTryManyInvitationsAsync()
    {
        await using var api = new SignInApi();
        using var browser = Browser(api);
        for (var attempt = 0; attempt < StaffRules.AttemptsPerAddress; attempt++)
        {
            using var refused = await OpenAsync(browser, StaffRules.GenerateToken());
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }

        using var limited = await OpenAsync(browser, StaffRules.GenerateToken());
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
    }

    private static Task<HttpResponseMessage> OpenAsync(HttpClient browser, string token) =>
        PostAsync(browser, OpenInvitation, new JsonObject { ["token"] = token });
}
