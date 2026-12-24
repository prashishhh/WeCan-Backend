using System.Net;
using Microsoft.Extensions.Configuration;
using WeCan.Infrastructure.Features.Login.ExternalSignIn;
using Xunit;
using static WeCan.Api.IntegrationTests.AppleSignInApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// What an Apple identity leads to: sign-up with a shared, hidden or missing address, sign-in of the linked account,
/// and the startup checks of the Apple settings.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AppleAccountTests
{
    [Fact]
    public async Task APrivateRelayAddressSignsUpAndThenSignsInWithAppleAsync()
    {
        await using var api = new AppleSignInApi();
        var person = NewPerson(privateRelay: true);
        var username = RegistrationCompletionApi.NewUsername();

        var userId = await api.SignUpAsync(person, username);

        // The relay address is the account's address: mail sent to it reaches the person through Apple.
        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.users u
            JOIN wecan.user_logins l ON l.user_id = u.id
            WHERE u.id = $1 AND u.normalized_email = upper($2) AND u.email_confirmed AND u.password_hash IS NULL
              AND l.login_provider = 'Apple' AND l.provider_key = $3 AND l.provider_display_name = 'Apple'
            """, userId, person.Email!, person.Subject));

        // Signing in with Apple again goes to that account.
        using var browser = api.Browser();
        using var signedIn = await api.SignInAsync(browser, person);
        using var redeemed = await SignInApi.RedeemAsync(browser, SignInApi.ReturnParameters(signedIn)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        var tokens = await RegistrationApi.ReadObjectAsync(redeemed);
        Assert.Equal(userId.ToString("D"),
            SignInApi.Segment(tokens["access_token"]!.GetValue<string>(), 1)["sub"]!.GetValue<string>());
    }

    [Fact]
    public async Task ASignUpWithoutAnAddressCreatesAnAccountWithoutEmailAsync()
    {
        await using var api = new AppleSignInApi();
        var person = NewPerson() with { Email = null };
        var username = RegistrationCompletionApi.NewUsername();

        var userId = await api.SignUpAsync(person, username);

        Assert.Equal(1, await api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.users u
            JOIN wecan.user_logins l ON l.user_id = u.id
            WHERE u.id = $1 AND u.email IS NULL AND u.password_hash IS NULL AND l.provider_key = $2
            """, userId, person.Subject));
        // No address, so no welcome email.
        Assert.DoesNotContain(api.Registration.Sender.Welcomed, sent => sent.Username == username);
    }

    [Fact]
    public async Task AnAppleAddressAnotherAccountHoldsIsNeverLinkedAsync()
    {
        await using var api = new AppleSignInApi();
        using var owner = api.Registration.Host.CreateClient();
        var email = RegistrationApi.NewAddress();
        await RegistrationCompletionApi.ReadyAsync(api.Registration, owner, RegistrationCompletionApi.NewUsername(),
            email);
        using var created = await RegistrationCompletionApi.CompleteAsync(owner);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var browser = api.Browser();
        var person = NewPerson() with { Email = email.ToLowerInvariant() };
        using var page = await api.SignInAsync(browser, person);

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("A WeCan account already uses this Apple account", await page.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_logins WHERE provider_key = $1", person.Subject));
    }

    [Theory]
    [InlineData("ClientId")]
    [InlineData("TeamId")]
    [InlineData("KeyId")]
    [InlineData("KeyPath")]
    public void PartialSettingsStopStartup(string missing)
    {
        using var apple = new FakeApple(() => DateTimeOffset.UtcNow);
        var section = Section(apple.Settings.Where(setting => setting.Key != "Apple:" + missing));

        var error = Assert.Throws<InvalidOperationException>(() => AppleSignInSettings.Read(section));
        Assert.Contains("or none", error.Message, StringComparison.Ordinal);
        Assert.Null(AppleSignInSettings.Read(Section([])));
    }

    [Fact]
    public void AnUnusableKeyStopsStartup()
    {
        using var apple = new FakeApple(() => DateTimeOffset.UtcNow);
        var other = Path.Combine(Path.GetTempPath(), $"wecan-apple-{Guid.NewGuid():N}.p8");
        try
        {
            File.WriteAllText(other, "not a key");
            Assert.Throws<InvalidOperationException>(() => AppleSignInSettings.Read(Section(With(apple, other))));

            // A P-384 key is a real key, but not one Apple issues for Sign in with Apple.
            using (var wrongCurve = System.Security.Cryptography.ECDsa.Create(
                System.Security.Cryptography.ECCurve.NamedCurves.nistP384))
            {
                File.WriteAllText(other, wrongCurve.ExportPkcs8PrivateKeyPem());
            }

            Assert.Throws<InvalidOperationException>(() => AppleSignInSettings.Read(Section(With(apple, other))));
            Assert.Throws<InvalidOperationException>(() =>
                AppleSignInSettings.Read(Section(With(apple, other + ".missing"))));

            // The settings never print the key.
            var settings = AppleSignInSettings.Read(Section(apple.Settings))!;
            Assert.Equal(nameof(AppleSignInSettings), settings.ToString());
            Assert.Equal([FakeApple.ClientId], settings.NotificationAudiences);

            // The optional bundle identifier is a second notification audience, and must look like one.
            Assert.Equal([FakeApple.ClientId, "com.wecan.app"], AppleSignInSettings.Read(Section(
                [.. apple.Settings, ("Apple:AppBundleId", "com.wecan.app")]))!.NotificationAudiences);
            Assert.Throws<InvalidOperationException>(() => AppleSignInSettings.Read(Section(
                [.. apple.Settings, ("Apple:AppBundleId", "com.wecan.app/../x")])));
        }
        finally
        {
            File.Delete(other);
        }
    }

    private static IEnumerable<(string Key, string Value)> With(FakeApple apple, string keyPath) =>
        apple.Settings.Select(setting => setting.Key == "Apple:KeyPath" ? (setting.Key, keyPath) : setting);

    private static IConfigurationSection Section(IEnumerable<(string Key, string Value)> settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(setting => KeyValuePair.Create(setting.Key, (string?)setting.Value)))
            .Build()
            .GetSection("Apple");
}
