using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.BrowseOpportunities;
using WeCan.Application.Features.Opportunities.CloseOpportunity;
using WeCan.Application.Features.Opportunities.CreateOpportunity;
using WeCan.Application.Features.Opportunities.GetOpportunity;
using WeCan.Application.Features.Opportunities.ListOpportunityCategories;
using WeCan.Application.Features.Opportunities.ListSkills;
using WeCan.Application.Features.Opportunities.Opportunities;
using WeCan.Application.Features.Opportunities.PublishOpportunity;
using WeCan.Application.Features.Opportunities.UpdateOpportunity;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Opportunities;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class OpportunityOperationTests
{
    private static readonly Guid Account = Guid.Parse("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Record = Guid.Parse("1b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly CurrentCaller Caller = new(new CallerIdentity.Account(Account, Guid.NewGuid()));
    private static readonly CurrentCaller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));
    private static readonly OpportunityCommand Valid = new("Photographer", "A small book", "study", ["writing"],
        "in_person", "np-kaski-pokhara", null, null);

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Rules(bool open = true, bool allows = true) : IFeatureSwitches, IPublicTextFilter
    {
        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(
                open ? new HashSet<DiscoveryFeature> { DiscoveryFeature.Opportunities } : []);

        public Task<bool> AllowsAsync(string text, CancellationToken cancellationToken) => Task.FromResult(allows);
    }

    private sealed class Records : IOpportunities
    {
        public List<string> Calls { get; } = [];

        public Listing? Listing { get; private set; }

        public Guid? ClientId { get; private set; }

        public Task<Outcome<IReadOnlyList<Choice>>> CategoriesAsync(Guid userId, CancellationToken cancellationToken) =>
            DoneAsync<IReadOnlyList<Choice>>("categories", []);

        public Task<Outcome<IReadOnlyList<Choice>>> SkillsAsync(Guid userId, CancellationToken cancellationToken) =>
            DoneAsync<IReadOnlyList<Choice>>("skills", []);

        public Task<Outcome<Guid>> CreateAsync(Guid userId, Listing listing, Guid? clientId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            ClientId = clientId;
            Listing = listing;
            return DoneAsync("create", Record);
        }

        public Task<Outcome<PlanAllowance>> ReadAllowanceAsync(Guid userId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("allowance", new PlanAllowance(3, null));

        public Task<Outcome<ChangedContent>> UpdateAsync(Guid userId, Guid opportunityId, Listing listing,
            DateTimeOffset now, CancellationToken cancellationToken) => DoneAsync("update", new ChangedContent("published", ChangeWaits: true));

        public Task<Outcome<OpportunityState>> PublishAsync(Guid userId, Guid opportunityId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("publish", OpportunityState.Waiting);

        public Task<Refusal?> CloseAsync(Guid userId, Guid opportunityId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add("close");
            return Task.FromResult<Refusal?>(null);
        }

        public Task<Outcome<OpportunityDetails>> GetAsync(Guid userId, Guid opportunityId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("get",
                new OpportunityDetails(null!, "", null, null, null, null));

        public Task<Outcome<Page<OpportunityCard>>> BrowseAsync(Guid userId, OpportunityFilter filter,
            PageRequest page, DateTimeOffset now, CancellationToken cancellationToken) =>
            DoneAsync("browse", new Page<OpportunityCard>([], null));

        public Task<IReadOnlyList<OpportunityCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> opportunityIds,
            DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OpportunityCard>>([]);

        public Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);

        private Task<Outcome<T>> DoneAsync<T>(string call, T value)
        {
            Calls.Add(call);
            return Task.FromResult<Outcome<T>>(new Outcome<T>.Done(value));
        }
    }

    [Fact]
    public async Task TheIdentifierOfTheAppReachesTheDraftAsync()
    {
        var records = new Records();
        Assert.Equal(new Refusal.Invalid("clientOpportunityId"),
            ReasonOf(await CreateAsync(records, Valid, clientId: Guid.Empty)));
        Assert.Empty(records.Calls);
        await CreateAsync(records, Valid, clientId: Record);
        Assert.Equal(Record, records.ClientId);
    }

    private static OpportunityCheck Check(Rules rules) => new(new PublicTextCheck(rules), Clock);

    private static Task<Outcome<Guid>> CreateAsync(Records records, OpportunityCommand command, Rules? rules = null,
        Guid? clientId = null)
    {
        rules ??= new Rules();
        return new CreateOpportunityHandler(new FeatureGate(Caller, rules), Check(rules), records, Clock)
            .HandleAsync(command, clientId, CancellationToken.None);
    }

    private static Refusal? ReasonOf(object? result) => result switch
    {
        null => null,
        Refusal refusal => refusal,
        _ => result.GetType().GetProperty("Reason")?.GetValue(result) as Refusal
    };

    [Fact]
    public async Task AListingIsCleanedBeforeItIsKeptAsync()
    {
        var records = new Records();
        var deadline = Clock.GetUtcNow().AddDays(3).ToOffset(TimeSpan.FromMinutes(345));
        Assert.Equal(Record, Assert.IsType<Outcome<Guid>.Done>(await CreateAsync(records,
            Valid with { Title = " Photographer ", Skills = ["writing", "writing"], Deadline = deadline })).Value);
        Assert.Equal("Photographer", records.Listing!.Title);
        Assert.Equal(["writing"], records.Listing.Skills);
        Assert.Equal((deadline, TimeSpan.Zero), (records.Listing.Deadline!.Value, records.Listing.Deadline.Value.Offset));
        Assert.IsType<Outcome<Guid>.Done>(await CreateAsync(records,
            Valid with { WorkArrangement = "remote", AreaCode = null, Skills = null }));
        Assert.Empty(records.Listing.Skills);
    }

    [Fact]
    public async Task AWrongListingReachesNothingAsync()
    {
        var records = new Records();
        foreach (var (field, command) in new (string, OpportunityCommand)[]
                 {
                     ("title", Valid with { Title = null }), ("title", Valid with { Title = "a\nb" }),
                     ("description", Valid with { Description = "a\0b" }), ("category", Valid with { Category = "A" }),
                     ("skills", Valid with { Skills = ["A"] }),
                     ("skills", Valid with { Skills = [.. Enumerable.Range(0, 11).Select(i => $"skill-{i}")] }),
                     ("workArrangement", Valid with { WorkArrangement = null }),
                     ("areaCode", Valid with { AreaCode = null }), ("areaCode", Valid with { AreaCode = "Pokhara" }),
                     ("areaCode", Valid with { WorkArrangement = "both", AreaCode = null }),
                     ("deadline", Valid with { Deadline = Clock.GetUtcNow() }),
                     ("deadline", Valid with
                     {
                         Deadline = Clock.GetUtcNow() + OpportunityRules.FarthestDeadline + TimeSpan.FromSeconds(1)
                     })
                 })
        {
            Assert.Equal(new Refusal.Invalid(field), ReasonOf(await CreateAsync(records, command)));
        }

        Assert.Equal(new Refusal.ContactDetails("description"),
            ReasonOf(await CreateAsync(records, Valid with { Description = "Ask 9841234567" })));
        Assert.Equal(new Refusal.TextNotAllowed("title"),
            ReasonOf(await CreateAsync(records, Valid, new Rules(allows: false))));
        var update = new UpdateOpportunityHandler(new FeatureGate(Caller, new Rules()), Check(new Rules()), records, Clock);
        Assert.Equal(new Refusal.Invalid("title"),
            ReasonOf(await update.HandleAsync(Record, Valid with { Title = "" }, default)));
        Assert.Empty(records.Calls);
    }

    [Fact]
    public void AFilterTakesOnlyCodes()
    {
        var filter = OpportunityFilter.TryCreate(["study", "study"], ["writing"], "remote", "np-kaski-pokhara", Record)!;
        Assert.Equal(["study"], filter.Categories);
        Assert.Equal((WorkArrangement.Remote, Record), (filter.Arrangement, filter.CommunityId));
        Assert.Null(OpportunityFilter.TryCreate(categories: ["A"]));
        Assert.Null(OpportunityFilter.TryCreate(skills: Enumerable.Range(0, 11).Select(i => $"skill-{i}")));
        Assert.Null(OpportunityFilter.TryCreate(arrangement: "office"));
        Assert.Null(OpportunityFilter.TryCreate(areaCode: "Pokhara"));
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
        var publish = await new PublishOpportunityHandler(gate, records, Clock).HandleAsync(Record, default);
        var update = await new UpdateOpportunityHandler(gate, Check(rules), records, Clock)
            .HandleAsync(Record, Valid, default);
        var saved = new SavedItemsFake();
        object?[] results =
        [
            publish, update,
            await new ListOpportunityCategoriesHandler(gate, records).HandleAsync(default),
            await new ListSkillsHandler(gate, records).HandleAsync(default),
            await new BrowseOpportunitiesHandler(gate, records, Clock).HandleAsync(
                new BrowseOpportunitiesCommand(null, null, null, null, null, null, null, null), default),
            await new CreateOpportunityHandler(gate, Check(rules), records, Clock).HandleAsync(Valid, null, default),
            await new GetOpportunityHandler(gate, records, saved, Clock).HandleAsync(Record, default),
            await new CloseOpportunityHandler(gate, records, Clock).HandleAsync(Record, default)
        ];
        Assert.Equal(expected is null ? [(SavedItemType.Opportunity, Record)] : [], saved.Asked);
        Assert.All(results, result => Assert.Equal(expected, ReasonOf(result)?.GetType().Name));
        Assert.Equal(expected is null ? results.Length : 0, records.Calls.Count);
        if (expected is null)
        {
            Assert.Equal("waiting_for_check", Assert.IsType<Outcome<string>.Done>(publish).Value);
            Assert.True(Assert.IsType<Outcome<ChangedContent>.Done>(update).Value.ChangeWaits);
        }
    }
}
