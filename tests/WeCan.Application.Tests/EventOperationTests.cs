using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Events.BrowseEvents;
using WeCan.Application.Features.Events.CancelEvent;
using WeCan.Application.Features.Events.CreateEvent;
using WeCan.Application.Features.Events.Events;
using WeCan.Application.Features.Events.GetEvent;
using WeCan.Application.Features.Events.ListEventRegistrations;
using WeCan.Application.Features.Events.ListEventUpdates;
using WeCan.Application.Features.Events.PublishEvent;
using WeCan.Application.Features.Events.RegisterForEvent;
using WeCan.Application.Features.Events.Registrations;
using WeCan.Application.Features.Events.RemoveEventRegistration;
using WeCan.Application.Features.Events.SendEventUpdate;
using WeCan.Application.Features.Events.UnregisterFromEvent;
using WeCan.Application.Features.Events.UpdateEvent;
using WeCan.Application.Features.Events.Updates;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Events;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class EventOperationTests
{
    private static readonly Guid Account = Guid.Parse("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Record = Guid.Parse("1b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly CurrentCaller Caller = new(new CallerIdentity.Account(Account, Guid.NewGuid()));
    private static readonly CurrentCaller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));
    private static readonly EventCommand Valid = new("Clean-up", "Two hours of work", "walking", "np-kaski-pokhara",
        Clock.GetUtcNow().AddDays(1), Clock.GetUtcNow().AddDays(2), "Asia/Kathmandu", "The boat house", null, null, 5,
        null, "public", null);

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Rules(bool open = true, bool allows = true) : IFeatureSwitches, IPublicTextFilter
    {
        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(
                open ? new HashSet<DiscoveryFeature> { DiscoveryFeature.Events } : []);

        public Task<bool> AllowsAsync(string text, CancellationToken cancellationToken) => Task.FromResult(allows);
    }

    private sealed class Records : IEvents, IEventRegistrations, IEventUpdates
    {
        public List<string> Calls { get; } = [];

        public EventPlan? Plan { get; private set; }

        public Guid? ClientId { get; private set; }

        public Task<Outcome<Guid>> CreateAsync(Guid userId, EventPlan plan, Guid? clientId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            (Plan, ClientId) = (plan, clientId);
            return DoneAsync("create", Record);
        }

        public Task<Outcome<EventAllowance>> ReadAllowanceAsync(Guid userId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("allowance", new EventAllowance(new PlanAllowance(0, Clock.GetUtcNow()), true));

        public Task<Outcome<ChangedContent>> UpdateAsync(Guid userId, Guid eventId, EventPlan plan,
            DateTimeOffset now, CancellationToken cancellationToken) =>
            DoneAsync("update", new ChangedContent("published", ChangeWaits: true));

        public Task<Outcome<EventState>> PublishAsync(Guid userId, Guid eventId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("publish", EventState.Waiting);

        public Task<Refusal?> CancelAsync(Guid userId, Guid eventId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("cancel");

        public Task<Outcome<EventDetails>> GetAsync(Guid userId, Guid eventId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("get",
                new EventDetails(null!, "", null, null, null, null, null, null));

        public Task<Outcome<Page<EventCard>>> BrowseAsync(Guid userId, PlanFilter filter, PageRequest page,
            DateTimeOffset now, CancellationToken cancellationToken) =>
            DoneAsync("browse", new Page<EventCard>([], null));

        public Task<IReadOnlyList<EventCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> eventIds,
            DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<EventCard>>([]);

        public Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<Refusal?> RegisterAsync(Guid userId, Guid eventId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("register");

        public Task<Refusal?> UnregisterAsync(Guid userId, Guid eventId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("unregister");

        public Task<Refusal?> RemoveAsync(Guid userId, Guid eventId, Guid otherId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("remove");

        public Task<Outcome<Guid>> SendAsync(Guid userId, Guid eventId, Guid clientId, string text, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("send " + text, Record);

        Task<Outcome<Page<EventRegistration>>> IEventRegistrations.ListAsync(Guid userId, Guid eventId,
            PageRequest page, CancellationToken cancellationToken) =>
            DoneAsync("registrations", new Page<EventRegistration>([], null));

        Task<Outcome<Page<EventUpdate>>> IEventUpdates.ListAsync(Guid userId, Guid eventId, PageRequest page,
            CancellationToken cancellationToken) => DoneAsync("updates", new Page<EventUpdate>([], null));

        private Task<Refusal?> DoneAsync(string call)
        {
            Calls.Add(call);
            return Task.FromResult<Refusal?>(null);
        }

        private Task<Outcome<T>> DoneAsync<T>(string call, T value)
        {
            Calls.Add(call);
            return Task.FromResult<Outcome<T>>(new Outcome<T>.Done(value));
        }
    }

    private static Task<Outcome<Guid>> CreateAsync(Records records, EventCommand command, Rules? rules = null,
        Guid? clientId = null)
    {
        rules ??= new Rules();
        return new CreateEventHandler(new FeatureGate(Caller, rules),
            new EventPlanCheck(new PublicTextCheck(rules), Clock), records, Clock)
            .HandleAsync(command, clientId, CancellationToken.None);
    }

    private static Refusal? ReasonOf(object? result) => result switch
    {
        null => null,
        Refusal refusal => refusal,
        _ => result.GetType().GetProperty("Reason")?.GetValue(result) as Refusal
    };

    [Fact]
    public async Task APlanIsCleanedBeforeItIsKeptAsync()
    {
        var records = new Records();
        Assert.Equal(Record, Assert.IsType<Outcome<Guid>.Done>(await CreateAsync(records,
            Valid with { Title = " Clean-up ", Venue = " ", OnlineLink = " https://meet.example.com/a " })).Value);
        Assert.Equal("Clean-up", records.Plan!.Title);
        Assert.Null(records.Plan.Venue);
        Assert.Equal("https://meet.example.com/a", records.Plan.OnlineLink!.Value);
        Assert.Null(records.Plan.RegistrationEndsAt);
    }

    [Fact]
    public async Task AWrongPlanReachesNothingAsync()
    {
        var records = new Records();
        foreach (var (field, command) in new (string, EventCommand)[]
                 {
                     ("title", Valid with { Title = null }), ("description", Valid with { Description = "a\0b" }),
                     ("category", Valid with { Category = "A" }), ("areaCode", Valid with { AreaCode = null }),
                     ("time", Valid with { EndsAt = Valid.StartsAt }), ("capacity", Valid with { Capacity = 1001 }),
                     ("venue", Valid with { Venue = "a\0b" }), ("venue", Valid with { Venue = null }),
                     ("onlineLink", Valid with { OnlineLink = "meet.example.com" }),
                     ("registrationEndsAt", Valid with { RegistrationEndsAt = Clock.GetUtcNow() }),
                     ("registrationEndsAt", Valid with { RegistrationEndsAt = Valid.EndsAt }),
                     ("visibility", Valid with { Visibility = "Public" }),
                     ("communityId", Valid with { Visibility = "community" })
                 })
        {
            Assert.Equal(new Refusal.Invalid(field), ReasonOf(await CreateAsync(records, command)));
        }

        Assert.Equal(new Refusal.ContactDetails("venue"),
            ReasonOf(await CreateAsync(records, Valid with { Venue = "Ask 9841234567" })));
        Assert.Equal(new Refusal.TextNotAllowed("title"),
            ReasonOf(await CreateAsync(records, Valid, new Rules(allows: false))));
        Assert.Equal(new Refusal.Invalid("clientEventId"),
            ReasonOf(await CreateAsync(records, Valid, clientId: Guid.Empty)));
        Assert.Empty(records.Calls);
    }

    [Fact]
    public async Task TheIdentifierOfTheAppReachesTheDraftAsync()
    {
        var records = new Records();
        await CreateAsync(records, Valid, clientId: Record);
        Assert.Equal(Record, records.ClientId);
    }

    [Fact]
    public async Task AnEventCanBeCorrectedAfterRegistrationEndedAsync()
    {
        var records = new Records();
        var rules = new Rules();
        var update = new UpdateEventHandler(new FeatureGate(Caller, rules),
            new EventPlanCheck(new PublicTextCheck(rules), Clock), records, Clock);
        Assert.IsType<Outcome<ChangedContent>.Done>(await update.HandleAsync(Record,
            Valid with { RegistrationEndsAt = Clock.GetUtcNow().AddDays(-1) }, default));
        Assert.Equal(["update"], records.Calls);
    }

    [Fact]
    public async Task ListsAndUpdatesCheckWhatTheAppSentAsync()
    {
        var records = new Records();
        var rules = new Rules();
        var gate = new FeatureGate(Caller, rules);
        var browse = new BrowseEventsHandler(gate, records, Clock);
        Assert.IsType<Refusal.Invalid>(ReasonOf(await browse.HandleAsync(
            new BrowseEventsCommand(null, "Pokhara", null, null, null, null, null, null, null), default)));
        Assert.IsType<Refusal.Invalid>(ReasonOf(await browse.HandleAsync(
            new BrowseEventsCommand(null, null, null, null, null, null, null, null, 0), default)));
        Assert.IsType<Refusal.Invalid>(ReasonOf(
            await new ListEventRegistrationsHandler(gate, records).HandleAsync(Record, "x", null, default)));
        Assert.IsType<Refusal.Invalid>(ReasonOf(
            await new ListEventUpdatesHandler(gate, records).HandleAsync(Record, null, 51, default)));
        var send = new SendEventUpdateHandler(gate, new PublicTextCheck(rules), records, Clock);
        Assert.Equal(new Refusal.Invalid("clientUpdateId"),
            ReasonOf(await send.HandleAsync(Record, Guid.Empty, "Hello", default)));
        Assert.Equal(new Refusal.Invalid("text"), ReasonOf(await send.HandleAsync(Record, Account, " ", default)));
        Assert.Equal(new Refusal.TextNotAllowed("text"), ReasonOf(await new SendEventUpdateHandler(gate,
            new PublicTextCheck(new Rules(allows: false)), records, Clock).HandleAsync(Record, Account, "Hi", default)));
        Assert.Empty(records.Calls);
        Assert.Null(ReasonOf(await send.HandleAsync(Record, Account, " Call 9841234567 ", default)));
        Assert.Equal(["send Call 9841234567"], records.Calls);
    }

    [Theory]
    [InlineData(false, false, "NotFound")]
    [InlineData(true, true, "Forbidden")]
    [InlineData(true, false, null)]
    public async Task EveryOperationAsksTheGateFirstAsync(bool open, bool outsider, string? expected)
    {
        var records = new Records();
        var rules = new Rules(open);
        var gate = new FeatureGate(outsider ? Outsider : Caller, rules);
        var texts = new PublicTextCheck(rules);
        var check = new EventPlanCheck(texts, Clock);
        var publish = await new PublishEventHandler(gate, records, Clock).HandleAsync(Record, default);
        var saved = new SavedItemsFake();
        object?[] results =
        [
            publish,
            await new BrowseEventsHandler(gate, records, Clock)
                .HandleAsync(new BrowseEventsCommand(null, null, null, null, null, null, null, null, null), default),
            await new CreateEventHandler(gate, check, records, Clock).HandleAsync(Valid, null, default),
            await new GetEventHandler(gate, records, saved, Clock).HandleAsync(Record, default),
            await new UpdateEventHandler(gate, check, records, Clock).HandleAsync(Record, Valid, default),
            await new CancelEventHandler(gate, records, Clock).HandleAsync(Record, default),
            await new RegisterForEventHandler(gate, records, Clock).HandleAsync(Record, default),
            await new UnregisterFromEventHandler(gate, records, Clock).HandleAsync(Record, default),
            await new ListEventRegistrationsHandler(gate, records).HandleAsync(Record, null, null, default),
            await new RemoveEventRegistrationHandler(gate, records, Clock).HandleAsync(Record, Account, default),
            await new ListEventUpdatesHandler(gate, records).HandleAsync(Record, null, null, default),
            await new SendEventUpdateHandler(gate, texts, records, Clock).HandleAsync(Record, Account, "Hi", default)
        ];
        Assert.Equal(expected is null ? [(SavedItemType.Event, Record)] : [], saved.Asked);
        Assert.All(results, result => Assert.Equal(expected, ReasonOf(result)?.GetType().Name));
        Assert.Equal(expected is null
            ? ["publish", "browse", "create", "get", "update", "cancel", "register", "unregister", "registrations",
                "remove", "updates", "send Hi"]
            : [], records.Calls);
        if (expected is null)
        {
            Assert.Equal("waiting_for_check", Assert.IsType<Outcome<string>.Done>(publish).Value);
        }
    }
}
