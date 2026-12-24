using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.Delivery;
using WeCan.Domain.Features.Registration;
using WeCan.Infrastructure;
using WeCan.Infrastructure.Features.Registration.Delivery;
using Xunit;
using CapturedLogs = WeCan.Api.IntegrationTests.GlobalExceptionHandlerTests.CapturedLogs;

namespace WeCan.Api.IntegrationTests;

/// <summary>Configuration of WhatsApp delivery and the daily budget, counted in the real database.</summary>
public sealed class PhoneDeliveryTests
{
    private const string Token = "EAAG_synthetic_token";
    private const string Code = "042917";
    private static readonly PhoneDestination Phone = PhoneDestination.TryCreate("+9779841234567", 977)!;

    private sealed class RecordingSender : IPhoneCodeSender
    {
        private int sent;

        public int Sent => sent;

        public Task<bool> SendVerificationCodeAsync(string phoneNumber, string code, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref sent);
            return Task.FromResult(true);
        }
    }

    [Fact]
    public void WithoutAnAccessTokenNothingIsSentAndNothingIsRequired()
    {
        using var provider = new ServiceCollection().AddLogging().AddPhoneDelivery(null).BuildServiceProvider();
        Assert.False(provider.GetRequiredService<PhoneDeliverySettings>().Enabled);
        Assert.IsType<UnavailablePhoneCodeSender>(provider.GetRequiredService<IPhoneCodeSender>());
        Assert.IsType<LibPhoneNumberParser>(provider.GetRequiredService<IPhoneNumberParser>());
    }

    [Fact]
    public void ConfiguredDeliveryUsesMetaWithPinnedDefaults()
    {
        using var provider = new ServiceCollection().AddLogging()
            .AddPhoneDelivery(Token, "106540352242922", "wecan_verification_code", dailyMessageLimit: "500")
            .BuildServiceProvider();
        Assert.Equal(new PhoneDeliverySettings(true, 500), provider.GetRequiredService<PhoneDeliverySettings>());
        Assert.IsType<MetaWhatsAppCodeSender>(provider.GetRequiredService<IPhoneCodeSender>());
        var options = provider.GetRequiredService<WhatsAppOptions>();
        Assert.Equal("en_US", options.TemplateLanguage);
        Assert.Equal("v26.0", options.ApiVersion);
        Assert.Equal(new Uri("https://graph.facebook.com/v26.0/106540352242922/messages"), options.Endpoint);
    }

    [Theory]
    [InlineData("106540352242922", "wecan_verification_code", null, null, null, "WhatsApp:DailyMessageLimit")]
    [InlineData("106540352242922", "wecan_verification_code", null, null, "0", "WhatsApp:DailyMessageLimit")]
    [InlineData("106540352242922", "wecan_verification_code", null, null, "-5", "WhatsApp:DailyMessageLimit")]
    [InlineData("106540352242922", "wecan_verification_code", null, null, "1000001", "WhatsApp:DailyMessageLimit")]
    [InlineData("106540352242922", "wecan_verification_code", null, null, "1e3", "WhatsApp:DailyMessageLimit")]
    [InlineData(null, "wecan_verification_code", null, null, "500", "WhatsApp:PhoneNumberId")]
    [InlineData("1065/../../me", "wecan_verification_code", null, null, "500", "WhatsApp:PhoneNumberId")]
    [InlineData("106540352242922", null, null, null, "500", "WhatsApp:TemplateName")]
    [InlineData("106540352242922", "WeCan Code", null, null, "500", "WhatsApp:TemplateName")]
    [InlineData("106540352242922", "wecan_verification_code", "english", null, "500", "WhatsApp:TemplateLanguage")]
    [InlineData("106540352242922", "wecan_verification_code", null, "26", "500", "WhatsApp:ApiVersion")]
    [InlineData("106540352242922", "wecan_verification_code", null, "v26.0/../x", "500", "WhatsApp:ApiVersion")]
    public void InvalidSettingsStopStartupWithoutPrintingTheToken(string? phoneNumberId, string? templateName,
        string? language, string? apiVersion, string? limit, string setting)
    {
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection()
            .AddPhoneDelivery(Token, phoneNumberId, templateName, language, apiVersion, limit));
        Assert.Contains(setting, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsedUpBudgetStopsSendingAndAlertsOnceAtEachThresholdAsync()
    {
        var logs = new CapturedLogs();
        var sender = new RecordingSender();
        await using var provider = Provider(logs, sender, dailyLimit: 5);

        // Twenty concurrent sends against a cap of five: exactly five go out on any number of servers.
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
        {
            await using var scope = provider.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<PhoneCodeDelivery>()
                .SendAsync(Phone, Code, CancellationToken.None);
        }));

        Assert.Equal(5, results.Count(sent => sent));
        Assert.Equal(5, sender.Sent);
        var alerts = logs.Entries.Where(e => e.Category == typeof(LoggedMessageBudgetAlerts).FullName).ToArray();
        Assert.Equal(3, alerts.Length);
        Assert.Equal(2, alerts.Count(e => e.Level == LogLevel.Warning));
        var usedUp = Assert.Single(alerts, e => e.Level == LogLevel.Error);
        Assert.Contains("used up", usedUp.Text, StringComparison.Ordinal);
        Assert.All(logs.Entries, e =>
        {
            Assert.DoesNotContain("9841234567", e.Text, StringComparison.Ordinal);
            Assert.DoesNotContain(Code, e.Text, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task ServersWithTheSameKeyShareOneBudgetAsync()
    {
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var firstSender = new RecordingSender();
        var secondSender = new RecordingSender();
        await using var first = Provider(new CapturedLogs(), firstSender, dailyLimit: 3, key);
        await using var second = Provider(new CapturedLogs(), secondSender, dailyLimit: 3, key);

        foreach (var provider in new[] { first, second, first, second, first })
        {
            await using var scope = provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<PhoneCodeDelivery>()
                .SendAsync(Phone, Code, CancellationToken.None);
        }

        Assert.Equal(3, firstSender.Sent + secondSender.Sent);
    }

    // A fresh verification key gives each test its own budget counter in the shared test database.
    private static ServiceProvider Provider(CapturedLogs logs, RecordingSender sender, int dailyLimit,
        string? verificationKey = null)
    {
        var services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(logs).SetMinimumLevel(LogLevel.Trace))
            .AddRegistration(Environment.GetEnvironmentVariable("WECAN_TEST_REGISTRATION")!,
                verificationKey ?? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)))
            .AddSharedRateLimits(Environment.GetEnvironmentVariable("WECAN_TEST_LIMITS")!)
            .AddPhoneDelivery(Token, "106540352242922", "wecan_verification_code",
                dailyMessageLimit: dailyLimit.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .AddSingleton<IPhoneCodeSender>(sender)
            .AddScoped<PhoneCodeDelivery>();
        return services.BuildServiceProvider(validateScopes: true);
    }
}
