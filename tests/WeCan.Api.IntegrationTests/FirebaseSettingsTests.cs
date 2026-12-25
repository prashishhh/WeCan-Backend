using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WeCan.Api.Features.Notifications.SendPhoneAlerts;
using WeCan.Application.Features.Notifications.PhoneAlerts;
using WeCan.Infrastructure.Features.Notifications.PhoneAlerts.Firebase;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>The key file of the service account: a broken one stops the server and is never repeated.</summary>
public sealed class FirebaseSettingsTests : IDisposable
{
    private const string Marker = "synthetic-content";
    private readonly string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public void Dispose() => File.Delete(path);

    private static JsonObject Valid()
    {
        using var key = RSA.Create(2048);
        return new JsonObject
        {
            ["type"] = "service_account",
            ["project_id"] = "wecan-test",
            ["private_key_id"] = "key-1",
            ["private_key"] = key.ExportPkcs8PrivateKeyPem(),
            ["client_email"] = "alerts@wecan-test.iam.gserviceaccount.com",
            ["token_uri"] = "https://attacker.invalid/token"
        };
    }

    private FirebaseSettings Read(string content)
    {
        File.WriteAllText(path, content);
        return FirebaseSettings.Read(path);
    }

    [Fact]
    public void AValidFileIsRead()
    {
        var settings = Read(Valid().ToJsonString());
        Assert.Equal(("wecan-test", "alerts@wecan-test.iam.gserviceaccount.com", "key-1"),
            (settings.ProjectId, settings.AccountEmail, settings.SigningKey.KeyId));
        Assert.NotEmpty(settings.SigningKey.Rsa.SignData([1], HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    [Theory]
    [InlineData("type", "authorized_user")]
    [InlineData("type", null)]
    [InlineData("project_id", null)]
    [InlineData("project_id", "wecan/../other")]
    [InlineData("client_email", "")]
    [InlineData("private_key_id", null)]
    [InlineData("private_key", null)]
    [InlineData("private_key", Marker)]
    [InlineData("private_key", "-----BEGIN PRIVATE KEY-----\nc3ludGhldGlj\n-----END PRIVATE KEY-----")]
    public void AnIncompleteFileStopsTheServer(string name, string? value)
    {
        var file = Valid();
        file[name] = value;
        AssertStops(() => Read(file.ToJsonString()));
    }

    [Theory]
    [InlineData("")]
    [InlineData(Marker)]
    [InlineData("[]")]
    public void AnythingElseStopsTheServer(string content) => AssertStops(() => Read(content));

    [Fact]
    public void AMissingFileStopsTheServer() => AssertStops(() => FirebaseSettings.Read(path + Marker));

    [Fact]
    public void TheServerSendsAlertsOnlyWithAKeyFile()
    {
        using var without = TokenServerHost.Create();
        Assert.False(without.Services.GetRequiredService<IPhoneAlertSender>().IsAvailable);
        Assert.DoesNotContain(without.Services.GetServices<IHostedService>(), service => service is PhoneAlertService);

        File.WriteAllText(path, Valid().ToJsonString());
        using var with = TokenServerHost.Create(clientAddress: null, ("Push:CredentialsPath", path));
        Assert.IsType<FirebaseAlertSender>(with.Services.GetRequiredService<IPhoneAlertSender>());

        using var broken = TokenServerHost.Create(clientAddress: null, ("Push:CredentialsPath", path + Marker));
        Assert.Throws<InvalidOperationException>(() => broken.Services);
    }

    private static void AssertStops(Func<object> read)
    {
        var failure = Assert.Throws<InvalidOperationException>(read);
        Assert.Contains("Push:CredentialsPath", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Marker, failure.ToString(), StringComparison.Ordinal);
    }
}
