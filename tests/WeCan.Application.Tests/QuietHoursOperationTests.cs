using WeCan.Application.Features.Notifications.GetQuietHours;
using WeCan.Application.Features.Notifications.QuietTimes;
using WeCan.Application.Features.Notifications.SaveQuietHours;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Notifications;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class QuietHoursOperationTests
{
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly Caller Person = new(new CallerIdentity.Account(Guid.NewGuid(), Guid.NewGuid()));
    private static readonly Caller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));

    private sealed class Caller(CallerIdentity identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Store(QuietTime? stored = null) : IQuietTimes
    {
        public List<QuietTime> Saved { get; } = [];

        public Task<QuietTime?> GetAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(stored);

        public Task<Refusal?> SaveAsync(Guid userId, QuietTime quiet, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Saved.Add(quiet);
            return Task.FromResult<Refusal?>(null);
        }
    }

    [Fact]
    public async Task OnlyAnEligibleAccountHasQuietHoursAsync()
    {
        var store = new Store();
        var outside = await new GetQuietHoursHandler(Outsider, store).HandleAsync(CancellationToken.None);
        Assert.IsType<Refusal.Forbidden>(Assert.IsType<Outcome<QuietTime>.Refused>(outside).Reason);
        var ineligible = await new GetQuietHoursHandler(Person, store).HandleAsync(CancellationToken.None);
        Assert.IsType<Refusal.NotEligible>(Assert.IsType<Outcome<QuietTime>.Refused>(ineligible).Reason);
        var found = await new GetQuietHoursHandler(Person, new Store(QuietTime.Off)).HandleAsync(CancellationToken.None);
        Assert.Equal(QuietTime.Off, Assert.IsType<Outcome<QuietTime>.Done>(found).Value);
        Assert.IsType<Refusal.Forbidden>(await new SaveQuietHoursHandler(Outsider, store, Clock)
            .HandleAsync(new SaveQuietHoursCommand(true, "22:00", "07:00", "Asia/Kathmandu"), CancellationToken.None));
        Assert.Empty(store.Saved);
    }

    [Fact]
    public async Task TheHoursAreReadAsTheyWereSentAsync()
    {
        var store = new Store();
        Assert.Null(await new SaveQuietHoursHandler(Person, store, Clock)
            .HandleAsync(new SaveQuietHoursCommand(false, "22:30", "06:45", "Asia/Dubai"), CancellationToken.None));
        Assert.Equal(new QuietTime(false, new QuietHours(new TimeOnly(22, 30), new TimeOnly(6, 45), "Asia/Dubai")),
            Assert.Single(store.Saved));
    }
}
