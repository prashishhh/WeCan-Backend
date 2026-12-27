using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.People.BrowsePeople;
using WeCan.Application.Features.People.BrowsePeopleCards;
using WeCan.Application.Features.People.ChoosePerson;
using WeCan.Application.Features.People.PersonChoices;
using WeCan.Application.Features.People.UndoPersonChoice;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.People;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Features.Registration;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class PersonChoiceHandlerTests
{
    private static readonly Guid Account = Guid.Parse("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Other = Guid.Parse("1b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly CurrentCaller Caller = new(new CallerIdentity.Account(Account, Guid.NewGuid()));
    private static readonly CurrentCaller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));
    private static readonly DiscoveryFeature[] Both = [DiscoveryFeature.People, DiscoveryFeature.Swiping];

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Switches(params DiscoveryFeature[] on) : IFeatureSwitches
    {
        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(on.ToHashSet());
    }

    private sealed class Choices(ChoiceSaving? saving = null, bool eligible = true) : IPersonChoices
    {
        public List<PersonChoice> Made { get; } = [];

        public int Undone { get; private set; }

        public Task<ChoiceSaving> ChooseAsync(Guid userId, Guid otherId, PersonChoice choice, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Assert.Equal((Account, Other, Clock.GetUtcNow()), (userId, otherId, now));
            Made.Add(choice);
            return Task.FromResult(saving ?? new ChoiceSaving.Saved());
        }

        public Task<bool> UndoAsync(Guid userId, Guid otherId, CancellationToken cancellationToken)
        {
            Assert.Equal((Account, Other), (userId, otherId));
            Undone++;
            return Task.FromResult(eligible);
        }

        public Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(3);
    }

    private sealed class People(PeopleReading reading) : IVisiblePeople
    {
        public List<RankedRequest> Asked { get; } = [];

        public Task<PeopleReading> BrowseUndecidedAsync(Guid userId, PeopleFilter filter, RankedRequest page,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Assert.Equal(Account, userId);
            Asked.Add(page);
            return Task.FromResult(reading);
        }

        public Task<PeopleReading> BrowseAsync(Guid userId, PeopleFilter filter, RankedRequest page, DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PersonReading> OpenAsync(Guid userId, Guid otherId, DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PersonReading> OpenAsync(Guid userId, Username username, DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>Counts every limit by its name, and refuses the one that is used up.</summary>
    private sealed class Limits(string? usedUp = null) : ISharedRateLimits
    {
        public List<string> Counted { get; } = [];

        public Task<TimeSpan?> TryAcquireAsync(SharedLimit limit, string partition, CancellationToken cancellationToken)
        {
            Assert.Equal(Account.ToString("D"), partition);
            Counted.Add($"{limit.Name}:{limit.Permits}");
            return Task.FromResult<TimeSpan?>(limit.Name == usedUp ? TimeSpan.FromHours(2) : null);
        }

        public Task<SharedLimitUsage> AcquireAsync(SharedLimit limit, string partition,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ResetAsync(SharedLimit limit, string partition, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private static Task<ChoosePersonResult> ChooseAsync(Choices choices, string? code = "connect",
        CurrentCaller? caller = null, DiscoveryFeature[]? on = null, Limits? limits = null, Guid? other = null) =>
        new ChoosePersonHandler(caller ?? Caller, new Switches(on ?? Both), choices, limits ?? new Limits(), Clock)
            .HandleAsync(other ?? Other, code, CancellationToken.None);

    private static Task<UndoPersonChoiceResult> UndoAsync(Choices choices, CurrentCaller? caller = null,
        DiscoveryFeature[]? on = null) =>
        new UndoPersonChoiceHandler(caller ?? Caller, new Switches(on ?? Both), choices)
            .HandleAsync(Other, CancellationToken.None);

    private static Task<BrowsePeopleResult> CardsAsync(People people, BrowsePeopleCommand? command = null,
        CurrentCaller? caller = null, DiscoveryFeature[]? on = null, Limits? limits = null) =>
        new BrowsePeopleCardsHandler(caller ?? Caller, new Switches(on ?? Both), people, limits ?? new Limits(), Clock)
            .HandleAsync(command ?? new BrowsePeopleCommand(), CancellationToken.None);

    [Fact]
    public async Task EveryChoiceCountsAndAWishCountsTwiceAsync()
    {
        var choices = new Choices();
        var limits = new Limits();
        Assert.IsType<ChoosePersonResult.Saved>(await ChooseAsync(choices, "not_now", limits: limits));
        Assert.Equal(["people-choices:500"], limits.Counted);
        Assert.IsType<ChoosePersonResult.Saved>(await ChooseAsync(choices, limits: limits));
        Assert.Equal(["people-choices:500", "people-choices:500", "people-connects:50"], limits.Counted);
        Assert.Equal([PersonChoice.NotNow, PersonChoice.Connect], choices.Made);
    }

    [Theory]
    [InlineData("people-choices")]
    [InlineData("people-connects")]
    public async Task AUsedUpLimitStopsBeforeTheDatabaseAsync(string limit)
    {
        var choices = new Choices();
        var refused = Assert.IsType<ChoosePersonResult.LimitReached>(
            await ChooseAsync(choices, limits: new Limits(limit)));
        Assert.Equal(TimeSpan.FromHours(2), refused.RetryAfter);
        Assert.Empty(choices.Made);
    }

    [Fact]
    public async Task AWrongChoiceIsNeitherCountedNorSavedAsync()
    {
        var choices = new Choices();
        var limits = new Limits();
        Assert.IsType<ChoosePersonResult.Forbidden>(await ChooseAsync(choices, caller: Outsider, limits: limits));
        Assert.IsType<ChoosePersonResult.Invalid>(await ChooseAsync(choices, "like", limits: limits));
        Assert.IsType<ChoosePersonResult.Invalid>(await ChooseAsync(choices, null, limits: limits));
        Assert.IsType<ChoosePersonResult.Invalid>(await ChooseAsync(choices, other: Account, limits: limits));
        foreach (var on in new DiscoveryFeature[][] { [], [DiscoveryFeature.People], [DiscoveryFeature.Swiping] })
        {
            Assert.IsType<ChoosePersonResult.NotFound>(await ChooseAsync(choices, on: on, limits: limits));
        }

        Assert.Empty(choices.Made);
        Assert.Empty(limits.Counted);
    }

    [Fact]
    public async Task ChoiceOutcomesAreMappedAsync()
    {
        var (connection, chat) = (Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(new ChoosePersonResult.Connected(connection, chat),
            await ChooseAsync(new Choices(new ChoiceSaving.Connected(connection, chat))));
        Assert.Equal(new ChoosePersonResult.AlreadyConnected(connection),
            await ChooseAsync(new Choices(new ChoiceSaving.AlreadyConnected(connection))));
        Assert.Equal(new ChoosePersonResult.RequestWaiting(connection, true),
            await ChooseAsync(new Choices(new ChoiceSaving.RequestWaiting(connection, true))));
        Assert.IsType<ChoosePersonResult.CallerHidden>(await ChooseAsync(new Choices(new ChoiceSaving.CallerHidden())));
        Assert.IsType<ChoosePersonResult.NotFound>(await ChooseAsync(new Choices(new ChoiceSaving.NotFound())));
        Assert.IsType<ChoosePersonResult.NotEligible>(await ChooseAsync(new Choices(new ChoiceSaving.NotEligible())));
    }

    [Fact]
    public async Task UndoNeedsAnAccountAndOpenSwitchesAsync()
    {
        var choices = new Choices();
        Assert.IsType<UndoPersonChoiceResult.Forbidden>(await UndoAsync(choices, Outsider));
        Assert.IsType<UndoPersonChoiceResult.NotFound>(await UndoAsync(choices, on: [DiscoveryFeature.People]));
        Assert.Equal(0, choices.Undone);
        Assert.IsType<UndoPersonChoiceResult.Undone>(await UndoAsync(choices));
        Assert.Equal(1, choices.Undone);
        Assert.IsType<UndoPersonChoiceResult.NotEligible>(await UndoAsync(new Choices(eligible: false)));
    }

    [Fact]
    public async Task CardsShareTheLimitOfTheListAndStartAtTheFirstAsync()
    {
        var people = new People(new PeopleReading.Found(new RankedPage<PersonCard>([], null)));
        var limits = new Limits();
        Assert.IsType<BrowsePeopleResult.Found>(
            await CardsAsync(people, new BrowsePeopleCommand(Cursor: "ignored", Limit: 5), limits: limits));
        Assert.Equal([new RankedRequest(0, 5)], people.Asked);
        Assert.Equal(["people-pages:60"], limits.Counted);

        Assert.IsType<BrowsePeopleResult.Forbidden>(await CardsAsync(people, caller: Outsider));
        Assert.IsType<BrowsePeopleResult.NotFound>(await CardsAsync(people, on: [DiscoveryFeature.People]));
        Assert.IsType<BrowsePeopleResult.NotFound>(await CardsAsync(people, on: [DiscoveryFeature.Swiping]));
        Assert.IsType<BrowsePeopleResult.Invalid>(await CardsAsync(people, new BrowsePeopleCommand(["dating"])));
        Assert.IsType<BrowsePeopleResult.Invalid>(await CardsAsync(people, new BrowsePeopleCommand(Limit: 51)));
        Assert.IsType<BrowsePeopleResult.LimitReached>(await CardsAsync(people, limits: new Limits("people-pages")));
        Assert.Single(people.Asked);

        Assert.IsType<BrowsePeopleResult.NotEligible>(
            await CardsAsync(new People(new PeopleReading.NotEligible())));
        Assert.Equal(["bio"], Assert.IsType<BrowsePeopleResult.Incomplete>(
            await CardsAsync(new People(new PeopleReading.Incomplete([ProfileField.Bio])))).Missing);
    }

    [Fact]
    public async Task TheCleanupHasANameAndCountsAsync()
    {
        var cleanup = new PersonChoiceCleanup(new Choices(), Clock);
        Assert.Equal("people choices", cleanup.Name);
        Assert.Equal(3, await cleanup.RunAsync(CancellationToken.None));
    }
}
