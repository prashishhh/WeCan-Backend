using System.Net;
using WeCan.Domain.Features.Registration;
using Xunit;
using static WeCan.Api.IntegrationTests.GoogleSignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// RedeemRegistrationHandoff end to end: the sign-up code from a Google sign-in becomes a registration token only
/// with the app's PKCE verifier, once, within two minutes.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RedeemRegistrationHandoffTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new GoogleSignInApi();
        using var browser = api.Browser();
        using var app = api.Registration.Host.CreateClient();
        var before = await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE event_type = $1",
            RegistrationEvents.HandoffRedeemed);
        var parameters = await api.HandoffAsync(browser, NewPerson());

        using var redeemed = await RedeemAsync(app, parameters["registration_code"]);

        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        Assert.Equal("no-store, no-cache", redeemed.Headers.CacheControl?.ToString());
        var body = await RegistrationApi.ReadObjectAsync(redeemed);
        Assert.Equal("verified", body["status"]!.GetValue<string>());
        Assert.Equal("resumeRegistration", body["nextStep"]!.GetValue<string>());
        var now = api.Registration.Clock.GetUtcNow();
        Assert.Equal(now.AddMinutes(30), body["tokenExpiresAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal(now.AddHours(24), body["draftExpiresAt"]!.GetValue<DateTimeOffset>());
        // Events carry no identifiers; the tests that record this one share a collection and never overlap.
        Assert.Equal(before + 1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_security_events WHERE event_type = $1",
            RegistrationEvents.HandoffRedeemed));

        // The token opens the draft at personal details.
        app.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",
            body["registrationToken"]!.GetValue<string>());
        using var progress = await RegistrationProfileApi.ProgressAsync(app);
        Assert.Equal(HttpStatusCode.OK, progress.StatusCode);
        Assert.Equal("personalDetails",
            (await RegistrationApi.ReadObjectAsync(progress))["nextStep"]!.GetValue<string>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new GoogleSignInApi();
        using var app = api.Registration.Host.CreateClient();

        // A wrong verifier gets nothing and ends the code, so the right one cannot follow.
        using (var browser = api.Browser())
        {
            var code = (await api.HandoffAsync(browser, NewPerson()))["registration_code"];
            using var wrong = await RedeemAsync(app, code, "x" + TokenServerHost.Verifier[1..]);
            await AssertRefusedAsync(wrong);
            using var right = await RedeemAsync(app, code);
            await AssertRefusedAsync(right);
        }

        // A code works once.
        using (var browser = api.Browser())
        {
            var code = (await api.HandoffAsync(browser, NewPerson()))["registration_code"];
            using var first = await RedeemAsync(app, code);
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            using var again = await RedeemAsync(app, code);
            await AssertRefusedAsync(again);
        }

        // A code expires after two minutes.
        using (var browser = api.Browser())
        {
            var code = (await api.HandoffAsync(browser, NewPerson()))["registration_code"];
            api.Registration.Clock.Advance(TimeSpan.FromMinutes(2));
            using var late = await RedeemAsync(app, code);
            await AssertRefusedAsync(late);
        }

        // Malformed input and unknown fields are refused without touching the database.
        using var malformed = await RedeemAsync(app, "short", "short");
        await AssertRefusedAsync(malformed);
        using var extra = await RegistrationApi.PostAsync(app, "/api/v1/registration/provider-handoff",
            """{"registrationCode":"a","codeVerifier":"b","password":"c"}""");
        Assert.Equal(HttpStatusCode.BadRequest, extra.StatusCode);

        // Without the token server the route does not exist.
        await using var off = new RegistrationApi();
        using var offClient = off.Host.CreateClient();
        using var missing = await RedeemAsync(offClient, new string('a', 43));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private static async Task AssertRefusedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_or_expired_code",
            (await RegistrationApi.ReadObjectAsync(response))["code"]!.GetValue<string>());
    }
}
