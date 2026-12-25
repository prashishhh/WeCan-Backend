using WeCan.Application.Features.Notifications.GetNotificationSettings;
using WeCan.Application.Features.Notifications.PhoneAlerts;
using WeCan.Application.Features.Notifications.Phones;
using WeCan.Application.Features.Notifications.RegisterPhone;
using WeCan.Application.Features.Notifications.RemovePhone;
using WeCan.Application.Features.Notifications.SaveNotificationSettings;
using WeCan.Application.Features.Notifications.SendPhoneAlerts;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Notifications;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class PhoneAlertOperationTests
{
    private static readonly Guid Account = Guid.Parse("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Session = Guid.Parse("1b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly CurrentCaller Caller = new(new CallerIdentity.Account(Account, Session));
    private static readonly CurrentCaller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Phones(AlertSettings? settings = null) : IPhones
    {
        public List<object> Calls { get; } = [];

        public Task<AlertSettings?> GetSettingsAsync(Guid userId, CancellationToken cancellationToken) =>
            Task.FromResult(settings);

        public Task<Refusal?> SaveSettingsAsync(Guid userId, AlertSettings settings, DateTimeOffset now,
            CancellationToken cancellationToken) => CallAsync(settings);

        public Task<Refusal?> RegisterAsync(Guid userId, Phone phone, DateTimeOffset now,
            CancellationToken cancellationToken) => CallAsync(phone);

        public Task RemoveAsync(Guid userId, Guid installationId, CancellationToken cancellationToken) =>
            CallAsync(installationId);

        public Task<int> RemoveOlderAsync(DateTimeOffset before, CancellationToken cancellationToken)
        {
            Calls.Add(before);
            return Task.FromResult(3);
        }

        private Task<Refusal?> CallAsync(object call)
        {
            Calls.Add(call);
            return Task.FromResult<Refusal?>(null);
        }
    }

    [Fact]
    public async Task OnlyAWeCanAccountHasPhonesAsync()
    {
        var phones = new Phones();
        var read = await new GetNotificationSettingsHandler(Outsider, phones).HandleAsync(CancellationToken.None);
        Assert.IsType<Refusal.Forbidden>(Assert.IsType<Outcome<AlertSettings>.Refused>(read).Reason);
        Assert.IsType<Refusal.Forbidden>(await new SaveNotificationSettingsHandler(Outsider, phones, Clock)
            .HandleAsync(new SaveNotificationSettingsCommand(true, true, true, true, true, true), CancellationToken.None));
        Assert.IsType<Refusal.Forbidden>(await new RegisterPhoneHandler(Outsider, phones, Clock)
            .HandleAsync(Guid.NewGuid(), "phone", "en", CancellationToken.None));
        Assert.IsType<Refusal.Forbidden>(await new RemovePhoneHandler(Outsider, phones)
            .HandleAsync(Guid.NewGuid(), CancellationToken.None));
        Assert.Empty(phones.Calls);
    }

    [Fact]
    public async Task SettingsOfAnIneligibleAccountAreRefusedAsync()
    {
        var read = await new GetNotificationSettingsHandler(Caller, new Phones()).HandleAsync(CancellationToken.None);
        Assert.IsType<Refusal.NotEligible>(Assert.IsType<Outcome<AlertSettings>.Refused>(read).Reason);
        var found = await new GetNotificationSettingsHandler(Caller, new Phones(AlertSettings.Everything))
            .HandleAsync(CancellationToken.None);
        Assert.Equal(AlertSettings.Everything, Assert.IsType<Outcome<AlertSettings>.Done>(found).Value);
    }

    [Fact]
    public async Task APhoneIsTiedToTheSignInOfTheTokenAsync()
    {
        var phones = new Phones();
        var installation = Guid.NewGuid();
        Assert.Null(await new RegisterPhoneHandler(Caller, phones, Clock)
            .HandleAsync(installation, "phone", "ne", CancellationToken.None));
        Assert.Equal(new Phone(installation, Session, "phone", AlertLanguage.Nepali), Assert.Single(phones.Calls));
    }

    [Fact]
    public async Task ForgottenPhonesAreCountedAsync()
    {
        var phones = new Phones();
        Assert.Equal(3, await new PhoneCleanup(phones, Clock).RunAsync(CancellationToken.None));
        Assert.Equal(Clock.GetUtcNow() - AlertRules.PhoneKeptFor, Assert.Single(phones.Calls));
    }

    private sealed class Queue(params PhoneAlert[] alerts) : IPhoneAlerts
    {
        private readonly Queue<PhoneAlert> waiting = new(alerts);

        public List<SettledAlert> Settled { get; } = [];

        public Task<IReadOnlyList<PhoneAlert>> TakeAsync(int most, DateTimeOffset now, DateTimeOffset until,
            CancellationToken cancellationToken)
        {
            Assert.True(until > now);
            var taken = new List<PhoneAlert>();
            while (taken.Count < most && waiting.TryDequeue(out var next))
            {
                taken.Add(next);
            }

            return Task.FromResult<IReadOnlyList<PhoneAlert>>(taken);
        }

        public Task SettleAsync(IReadOnlyCollection<SettledAlert> alerts, CancellationToken cancellationToken)
        {
            Settled.AddRange(alerts);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<HeldAlerts>> TakeHeldAsync(int most, DateTimeOffset now, DateTimeOffset until,
            CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<HeldAlerts>>([]);

        public Task SettleHeldAsync(IReadOnlyCollection<SettledHeldAlerts> phones,
            CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Sender(AlertOutcome outcome, TimeSpan? retryAfter = null) : IPhoneAlertSender
    {
        private int calls;

        public int Calls => calls;

        public bool IsAvailable => true;

        public Task<AlertDelivery> SendAsync(AlertMessage message, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref calls);
            return Task.FromResult(new AlertDelivery(outcome, retryAfter));
        }
    }

    private static PhoneAlert Alert(NotificationKind kind = NotificationKind.MessageReceived, int attempts = 1,
        AlertSettings? settings = null, bool isWanted = true, TimeSpan age = default) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "phone", AlertLanguage.English, kind, Guid.NewGuid(),
            Clock.GetUtcNow() - age, attempts, settings ?? AlertSettings.Everything, isWanted);

    [Fact]
    public async Task EveryBatchIsSentAsync()
    {
        var queue = new Queue([.. Enumerable.Range(0, SendPhoneAlertsHandler.BatchSize + 5).Select(_ => Alert())]);
        var sender = new Sender(AlertOutcome.Sent);
        Assert.Equal(SendPhoneAlertsHandler.BatchSize + 5,
            await new SendPhoneAlertsHandler(queue, sender, Clock).HandleAsync(CancellationToken.None));
        Assert.Equal(SendPhoneAlertsHandler.BatchSize + 5, sender.Calls);
        Assert.All(queue.Settled, item => Assert.Equal(AlertFate.Over, item.Fate));
    }

    [Fact]
    public async Task WhatNoLongerMattersIsDroppedUnsentAsync()
    {
        var queue = new Queue(Alert(isWanted: false), Alert(NotificationKind.PhotoApproved),
            Alert(settings: AlertSettings.Everything with { Messages = false }), Alert(age: AlertRules.TriedFor));
        var sender = new Sender(AlertOutcome.Sent);
        Assert.Equal(0, await new SendPhoneAlertsHandler(queue, sender, Clock).HandleAsync(CancellationToken.None));
        Assert.Equal(0, sender.Calls);
        Assert.Equal(4, queue.Settled.Count(item => item.Fate == AlertFate.Over));
    }

    [Theory]
    [InlineData(AlertOutcome.Refused, 1, null, AlertFate.Over, null)]
    [InlineData(AlertOutcome.PhoneGone, 1, null, AlertFate.PhoneGone, null)]
    [InlineData(AlertOutcome.Unavailable, 1, null, AlertFate.TryAgain, 1)]
    [InlineData(AlertOutcome.Unavailable, 3, null, AlertFate.TryAgain, 4)]
    [InlineData(AlertOutcome.Unavailable, 1, 7, AlertFate.TryAgain, 7)]
    [InlineData(AlertOutcome.Unavailable, 1, 120, AlertFate.Over, null)]
    public async Task AFailureIsSettledByItsMeaningAsync(AlertOutcome outcome, int attempts, int? asked, AlertFate fate,
        int? minutes)
    {
        var queue = new Queue(Alert(attempts: attempts));
        var sender = new Sender(outcome, asked is null ? null : TimeSpan.FromMinutes(asked.Value));
        Assert.Equal(0, await new SendPhoneAlertsHandler(queue, sender, Clock).HandleAsync(CancellationToken.None));
        var settled = Assert.Single(queue.Settled);
        Assert.Equal((fate, minutes is null ? null : Clock.GetUtcNow().AddMinutes(minutes.Value)),
            (settled.Fate, settled.NextAt));
    }

    [Fact]
    public void EachSwitchStandsForItsGroup()
    {
        var all = AlertSettings.Everything;
        foreach (var (group, settings) in new[]
        {
            (AlertGroup.Messages, all with { Messages = false }), (AlertGroup.Requests, all with { Requests = false }),
            (AlertGroup.Invitations, all with { Invitations = false }), (AlertGroup.Answers, all with { Answers = false }),
            (AlertGroup.Changes, all with { Changes = false }), (AlertGroup.Reminders, all with { Reminders = false })
        })
        {
            Assert.All(Enum.GetValues<AlertGroup>(), item => Assert.Equal(item != group, settings.Allows(item)));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => all.Allows((AlertGroup)99));
    }
}
