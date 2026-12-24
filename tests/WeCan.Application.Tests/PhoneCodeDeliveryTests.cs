using WeCan.Application.Features.Registration.Delivery;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Registration;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class PhoneCodeDeliveryTests
{
    private const string Code = "042917";
    private static readonly PhoneDestination Phone = PhoneDestination.TryCreate("+9779841234567", 977)!;

    private sealed class Sender(bool accepts = true) : IPhoneCodeSender
    {
        public List<(string Number, string Code)> Sent { get; } = [];

        public Task<bool> SendVerificationCodeAsync(string phoneNumber, string code, CancellationToken cancellationToken)
        {
            Sent.Add((phoneNumber, code));
            return Task.FromResult(accepts);
        }
    }

    // Mirrors the database counter: the count stops one above the permits once the limit is passed.
    private sealed class Limits : ISharedRateLimits
    {
        private int hits;

        public List<SharedLimit> Counted { get; } = [];

        public Task<TimeSpan?> TryAcquireAsync(SharedLimit limit, string partition, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SharedLimitUsage> AcquireAsync(SharedLimit limit, string partition,
            CancellationToken cancellationToken)
        {
            Counted.Add(limit);
            hits = Math.Min(hits, limit.Permits) + 1;
            return Task.FromResult(new SharedLimitUsage(hits,
                hits <= limit.Permits ? null : TimeSpan.FromHours(3)));
        }

        public Task ResetAsync(SharedLimit limit, string partition, CancellationToken cancellationToken)
        {
            Reset.Add((limit.Name, partition));
            return Task.CompletedTask;
        }

        public List<(string Limit, string Partition)> Reset { get; } = [];
    }

    private sealed class Alerts : IMessageBudgetAlerts
    {
        public List<int> Raised { get; } = [];

        public void BudgetReached(int percentage, int dailyLimit) => Raised.Add(percentage);
    }

    [Fact]
    public async Task WithinBudgetTheCodeIsSentAsync()
    {
        var sender = new Sender();
        var limits = new Limits();
        var delivery = new PhoneCodeDelivery(sender, limits, new Alerts(), new PhoneDeliverySettings(true, 100));

        Assert.True(await delivery.SendAsync(Phone, Code, CancellationToken.None));
        Assert.Equal(("+9779841234567", Code), Assert.Single(sender.Sent));
        var limit = Assert.Single(limits.Counted);
        Assert.Equal(PhoneCodeDelivery.BudgetName, limit.Name);
        Assert.Equal(100, limit.Permits);
        Assert.Equal(TimeSpan.FromDays(1), limit.Window);
    }

    [Fact]
    public async Task UsedUpBudgetStopsSendingAsync()
    {
        var sender = new Sender();
        var alerts = new Alerts();
        var delivery = new PhoneCodeDelivery(sender, new Limits(), alerts, new PhoneDeliverySettings(true, 10));

        for (var message = 0; message < 10; message++)
        {
            Assert.True(await delivery.SendAsync(Phone, Code, CancellationToken.None));
        }

        Assert.False(await delivery.SendAsync(Phone, Code, CancellationToken.None));
        Assert.False(await delivery.SendAsync(Phone, Code, CancellationToken.None));
        Assert.Equal(10, sender.Sent.Count);
        Assert.Equal([50, 80, 100], alerts.Raised);
    }

    [Fact]
    public async Task DisabledDeliveryNeitherCountsNorSendsAsync()
    {
        var sender = new Sender();
        var limits = new Limits();
        var delivery = new PhoneCodeDelivery(sender, limits, new Alerts(), PhoneDeliverySettings.Disabled);

        Assert.False(await delivery.SendAsync(Phone, Code, CancellationToken.None));
        Assert.Empty(sender.Sent);
        Assert.Empty(limits.Counted);
    }

    [Fact]
    public async Task ProviderFailureIsReportedAndStillCountsAsync()
    {
        var limits = new Limits();
        var delivery = new PhoneCodeDelivery(new Sender(accepts: false), limits, new Alerts(),
            new PhoneDeliverySettings(true, 100));

        Assert.False(await delivery.SendAsync(Phone, Code, CancellationToken.None));
        Assert.Single(limits.Counted);
    }

    [Fact]
    public async Task MissingDestinationIsRefusedAsync()
    {
        var delivery = new PhoneCodeDelivery(new Sender(), new Limits(), new Alerts(), new PhoneDeliverySettings(true, 1));
        await Assert.ThrowsAsync<ArgumentNullException>(() => delivery.SendAsync(null!, Code, CancellationToken.None));
    }
}
