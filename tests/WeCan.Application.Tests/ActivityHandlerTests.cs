using WeCan.Application.Features.Activities.AcceptActivityMember;
using WeCan.Application.Features.Activities.Activities;
using WeCan.Application.Features.Activities.BrowseActivities;
using WeCan.Application.Features.Activities.CancelActivity;
using WeCan.Application.Features.Activities.CreateActivity;
using WeCan.Application.Features.Activities.DeclineActivityMember;
using WeCan.Application.Features.Activities.GetActivity;
using WeCan.Application.Features.Activities.InviteToActivity;
using WeCan.Application.Features.Activities.JoinActivity;
using WeCan.Application.Features.Activities.LeaveActivity;
using WeCan.Application.Features.Activities.ListActivityMembers;
using WeCan.Application.Features.Activities.Members;
using WeCan.Application.Features.Activities.PublishActivity;
using WeCan.Application.Features.Activities.RemoveActivityMember;
using WeCan.Application.Features.Activities.UpdateActivity;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Plans.KeepPlanTime;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Activities;
using WeCan.Domain.Features.Discovery;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class ActivityHandlerTests
{
    private static readonly Guid Account = Guid.Parse("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Record = Guid.Parse("1b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly CurrentCaller Caller = new(new CallerIdentity.Account(Account, Guid.NewGuid()));
    private static readonly CurrentCaller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));
    private static readonly ActivityCommand Valid = new("Walk", "An easy walk", "walking", "np-kaski-pokhara",
        Clock.GetUtcNow().AddDays(1), Clock.GetUtcNow().AddDays(2), "Asia/Kathmandu", " ", null, null, 5, "open",
        "public", null, null);

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Rules(bool open = true, bool allows = true) : IFeatureSwitches, IPublicTextFilter
    {
        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(
                open ? new HashSet<DiscoveryFeature> { DiscoveryFeature.Activities } : []);

        public Task<bool> AllowsAsync(string text, CancellationToken cancellationToken) => Task.FromResult(allows);
    }

    private sealed class Records : IActivities, IActivityMembers, IPlanTimes
    {
        public List<string> Calls { get; } = [];

        public ActivityPlan? Plan { get; private set; }

        public Guid? ClientId { get; private set; }

        public Task<Outcome<Guid>> CreateAsync(Guid userId, ActivityPlan plan, Guid? clientId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            (Plan, ClientId) = (plan, clientId);
            return DoneAsync("create", Record);
        }

        public Task<Outcome<PlanAllowance>> ReadAllowanceAsync(Guid userId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("allowance", new PlanAllowance(2, null));

        public Task<Refusal?> UpdateAsync(Guid userId, Guid activityId, ActivityPlan plan, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("update");

        public Task<Refusal?> PublishAsync(Guid userId, Guid activityId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("publish");

        public Task<Refusal?> CancelAsync(Guid userId, Guid activityId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("cancel");

        public Task<Outcome<ActivityDetails>> GetAsync(Guid userId, Guid activityId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("get",
                new ActivityDetails(null!, "", null, false, null, null, false, null));

        public Task<Outcome<Page<ActivityCard>>> BrowseAsync(Guid userId, PlanFilter filter, PageRequest page,
            DateTimeOffset now, CancellationToken cancellationToken) =>
            DoneAsync("browse", new Page<ActivityCard>([], null));

        public Task<IReadOnlyList<ActivityCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> activityIds,
            DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActivityCard>>([]);

        public Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<int> KeepTimeAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(2);

        public Task<Outcome<ActivityMemberState>> JoinAsync(Guid userId, Guid activityId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("join", ActivityMemberState.Pending);

        public Task<Refusal?> LeaveAsync(Guid userId, Guid activityId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("leave");

        public Task<Refusal?> InviteAsync(Guid userId, Guid activityId, Guid otherId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("invite");

        public Task<Refusal?> DecideAsync(Guid userId, Guid activityId, Guid otherId, HostDecision decision,
            DateTimeOffset now, CancellationToken cancellationToken) => DoneAsync(decision.ToString());

        public Task<Outcome<Page<ActivityMember>>> ListAsync(Guid userId, Guid activityId, ActivityMemberState state,
            PageRequest page, CancellationToken cancellationToken) =>
            DoneAsync(state.ToString(), new Page<ActivityMember>([], null));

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

    private static Task<Outcome<Guid>> CreateAsync(Records records, ActivityCommand command, Rules? rules = null,
        Guid? clientId = null)
    {
        rules ??= new Rules();
        return new CreateActivityHandler(new FeatureGate(Caller, rules),
            new ActivityPlanCheck(new PublicTextCheck(rules), Clock), records, Clock)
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
        Assert.Equal(Record, Assert.IsType<Outcome<Guid>.Done>(
            await CreateAsync(records, Valid with { Title = " Walk ", CostNote = "" })).Value);
        Assert.Equal("Walk", records.Plan!.Title);
        Assert.Null(records.Plan.MeetingPlace);
        Assert.Null(records.Plan.CostNote);
        Assert.False(records.Plan.PlaceForEveryone);
    }

    [Fact]
    public async Task AWrongPlanReachesNothingAsync()
    {
        var records = new Records();
        foreach (var (field, command) in new (string, ActivityCommand)[]
                 {
                     ("title", Valid with { Title = null }), ("description", Valid with { Description = "a\0b" }),
                     ("category", Valid with { Category = "A" }), ("areaCode", Valid with { AreaCode = null }),
                     ("time", Valid with { EndsAt = Valid.StartsAt }), ("capacity", Valid with { Capacity = 51 }),
                     ("meetingPlace", Valid with { MeetingPlace = "a\0b" }),
                     ("placeShownTo", Valid with { PlaceShownTo = "" }), ("joining", Valid with { Joining = null }),
                     ("communityId", Valid with { Visibility = "community" }),
                     ("communityId", Valid with { Visibility = "invite_only", CommunityId = Record }),
                     ("visibility", Valid with { Visibility = "Public" }),
                     ("costNote", Valid with { CostNote = new string('a', 141) })
                 })
        {
            Assert.Equal(new Refusal.Invalid(field), ReasonOf(await CreateAsync(records, command)));
        }

        Assert.Equal(new Refusal.ContactDetails("costNote"),
            ReasonOf(await CreateAsync(records, Valid with { CostNote = "Pay 9841234567" })));
        Assert.Equal(new Refusal.TextNotAllowed("title"),
            ReasonOf(await CreateAsync(records, Valid, new Rules(allows: false))));
        Assert.Equal(new Refusal.Invalid("clientActivityId"),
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
    public async Task ListsCheckWhatTheAppSentAsync()
    {
        var records = new Records();
        var gate = new FeatureGate(Caller, new Rules());
        var browse = new BrowseActivitiesHandler(gate, records, Clock);
        var start = Clock.GetUtcNow();
        foreach (var wrong in new BrowseActivitiesCommand[]
                 {
                     new([.. Enumerable.Range(0, 11).Select(index => "a" + index)], null, null, null, null, null, null, null,
                         null),
                     new(null, "Pokhara", null, null, null, null, null, null, null),
                     new(null, null, start, start, null, null, null, null, null),
                     new(null, null, null, null, null, null, null, "x", null),
                     new(null, null, null, null, null, null, null, null, 0)
                 })
        {
            Assert.IsType<Refusal.Invalid>(ReasonOf(await browse.HandleAsync(wrong, default)));
        }

        var members = new ListActivityMembersHandler(gate, records);
        Assert.IsType<Refusal.Invalid>(ReasonOf(await members.HandleAsync(Record, "withdrawn", null, null, default)));
        Assert.IsType<Refusal.Invalid>(ReasonOf(await members.HandleAsync(Record, "accepted", null, 51, default)));
        Assert.Empty(records.Calls);
        Assert.Null(ReasonOf(await members.HandleAsync(Record, "invited", null, null, default)));
        Assert.Equal(["Invited"], records.Calls);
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
        var check = new ActivityPlanCheck(new PublicTextCheck(rules), Clock);
        var saved = new SavedItemsFake();
        object?[] results =
        [
            await new BrowseActivitiesHandler(gate, records, Clock)
                .HandleAsync(new BrowseActivitiesCommand(null, null, null, null, null, null, null, null, null), default),
            await new CreateActivityHandler(gate, check, records, Clock).HandleAsync(Valid, null, default),
            await new GetActivityHandler(gate, records, saved, Clock).HandleAsync(Record, default),
            await new UpdateActivityHandler(gate, check, records, Clock).HandleAsync(Record, Valid, default),
            await new PublishActivityHandler(gate, records, Clock).HandleAsync(Record, default),
            await new CancelActivityHandler(gate, records, Clock).HandleAsync(Record, default),
            await new JoinActivityHandler(gate, records, Clock).HandleAsync(Record, default),
            await new LeaveActivityHandler(gate, records, Clock).HandleAsync(Record, default),
            await new InviteToActivityHandler(gate, records, Clock).HandleAsync(Record, Account, default),
            await new ListActivityMembersHandler(gate, records).HandleAsync(Record, "accepted", null, null, default),
            await new AcceptActivityMemberHandler(gate, records, Clock).HandleAsync(Record, Account, default),
            await new DeclineActivityMemberHandler(gate, records, Clock).HandleAsync(Record, Account, default),
            await new RemoveActivityMemberHandler(gate, records, Clock).HandleAsync(Record, Account, default)
        ];
        Assert.Equal(expected is null ? [(SavedItemType.Activity, Record)] : [], saved.Asked);
        Assert.All(results, result => Assert.Equal(expected, ReasonOf(result)?.GetType().Name));
        Assert.Equal(expected is null
            ? ["browse", "create", "get", "update", "publish", "cancel", "join", "leave", "invite", "Accepted", "Accept",
                "Decline", "Remove"]
            : [], records.Calls);
    }

    [Fact]
    public async Task TheTimeOfEveryFeatureIsKeptAsync() => Assert.Equal(4,
        await new KeepPlanTimeHandler([new Records(), new Records()], Clock).HandleAsync(default));
}
