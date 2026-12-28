using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Notifications.DispatchEvents;
using WeCan.Application.Features.Notifications.ListNotifications;
using WeCan.Application.Features.Notifications.MarkNotificationRead;
using WeCan.Application.Features.Notifications.MarkNotificationsRead;
using WeCan.Application.Features.Notifications.NotificationList;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Notifications;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class NotificationHandlerTests
{
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly CurrentCaller Caller = new(new CallerIdentity.Account(Guid.NewGuid(), Guid.NewGuid()));
    private static readonly CurrentCaller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Switches : IFeatureSwitches
    {
        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(new HashSet<DiscoveryFeature>());
    }

    private sealed class Notifications(NotificationReading reading = NotificationReading.Done, bool eligible = true,
        int waiting = 0) : INotifications
    {
        public int Waiting { get; private set; } = waiting;
        public int Batches { get; private set; }
        public DateTimeOffset? ReadUntil { get; private set; }
        public DateTimeOffset? RemovedBefore { get; private set; }

        public Task<NotificationPage?> ListAsync(Guid userId, PageRequest page, CancellationToken cancellationToken) =>
            Task.FromResult(eligible ? new NotificationPage(new Page<Notification>([], null), 7) : null);

        public Task<NotificationReading> MarkReadAsync(Guid userId, Guid notificationId, DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult(reading);

        public Task<bool> MarkAllReadAsync(Guid userId, DateTimeOffset until, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            ReadUntil = until;
            return Task.FromResult(eligible);
        }

        public Task<int> DispatchAsync(int most, CancellationToken cancellationToken)
        {
            Batches++;
            var handled = Math.Min(most, Waiting);
            Waiting -= handled;
            return Task.FromResult(handled);
        }

        public Task<int> RemoveOlderAsync(DateTimeOffset before, CancellationToken cancellationToken)
        {
            RemovedBefore = before;
            return Task.FromResult(1);
        }
    }

    [Fact]
    public async Task ListOutcomesAreMappedAsync()
    {
        static Task<ListNotificationsResult> ListAsync(CurrentCaller caller, bool eligible = true, int? limit = null) =>
            new ListNotificationsHandler(caller, new Notifications(eligible: eligible),
                    new NotificationSubjects(new Switches(), [], null!))
                .HandleAsync(null, limit, CancellationToken.None);
        Assert.Equal(7, Assert.IsType<ListNotificationsResult.Found>(await ListAsync(Caller)).Unread);
        Assert.IsType<ListNotificationsResult.Invalid>(await ListAsync(Caller, limit: 0));
        Assert.IsType<ListNotificationsResult.NotEligible>(await ListAsync(Caller, eligible: false));
        Assert.IsType<ListNotificationsResult.Forbidden>(await ListAsync(Outsider));
    }

    [Fact]
    public async Task ReadingOutcomesAreMappedAsync()
    {
        static Task<MarkNotificationReadResult> ReadAsync(CurrentCaller caller, NotificationReading reading) =>
            new MarkNotificationReadHandler(caller, new Notifications(reading), Clock)
                .HandleAsync(Guid.NewGuid(), CancellationToken.None);
        Assert.IsType<MarkNotificationReadResult.Marked>(await ReadAsync(Caller, NotificationReading.Done));
        Assert.IsType<MarkNotificationReadResult.NotFound>(await ReadAsync(Caller, NotificationReading.NotFound));
        Assert.IsType<MarkNotificationReadResult.NotEligible>(await ReadAsync(Caller, NotificationReading.NotEligible));
        Assert.IsType<MarkNotificationReadResult.Forbidden>(await ReadAsync(Outsider, NotificationReading.Done));
    }

    [Fact]
    public async Task ReadingUpToATimeIsMappedAsync()
    {
        static Task<Refusal?> ReadAsync(CurrentCaller caller, Notifications notifications, DateTimeOffset? until) =>
            new MarkNotificationsReadHandler(caller, notifications, Clock).HandleAsync(until, CancellationToken.None);
        var until = Clock.GetUtcNow().AddMinutes(-1);
        var notifications = new Notifications();
        Assert.Equal("until", Assert.IsType<Refusal.Invalid>(await ReadAsync(Caller, notifications, null)).Field);
        Assert.IsType<Refusal.Forbidden>(await ReadAsync(Outsider, notifications, until));
        Assert.Null(notifications.ReadUntil);
        Assert.Null(await ReadAsync(Caller, notifications, until));
        Assert.Equal(until, notifications.ReadUntil);
        Assert.IsType<Refusal.NotEligible>(await ReadAsync(Caller, new Notifications(eligible: false), until));
    }

    [Fact]
    public async Task EveryWaitingEventIsHandledInBatchesAsync()
    {
        var notifications = new Notifications(waiting: DispatchEventsHandler.BatchSize * 2 + 3);
        Assert.Equal(DispatchEventsHandler.BatchSize * 2 + 3,
            await new DispatchEventsHandler(notifications).HandleAsync(CancellationToken.None));
        Assert.Equal(3, notifications.Batches);
        Assert.Equal(0, notifications.Waiting);
    }

    [Fact]
    public async Task CleanupRemovesWhatIsOlderThanNinetyDaysAsync()
    {
        var notifications = new Notifications();
        Assert.Equal(1, await new NotificationCleanup(notifications, Clock).RunAsync(CancellationToken.None));
        Assert.Equal(Clock.GetUtcNow() - NotificationRules.KeptFor, notifications.RemovedBefore);
    }
}
