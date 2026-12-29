using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.People.BrowsePeople;
using WeCan.Application.Features.People.FindPersonByUsername;
using WeCan.Application.Features.People.GetPerson;
using WeCan.Application.Features.People.VisiblePeople;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;
using WeCan.Application.RateLimiting;
using WeCan.Domain.Features.Connections;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.People;
using WeCan.Domain.Features.Profiles;
using WeCan.Domain.Features.Registration;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class PeopleHandlerTests
{
    private static readonly Guid Account = Guid.Parse("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Other = Guid.Parse("1b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly CurrentCaller Caller = new(new CallerIdentity.Account(Account, Guid.NewGuid()));
    private static readonly CurrentCaller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Switches(params DiscoveryFeature[] on) : IFeatureSwitches
    {
        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(on.ToHashSet());
    }

    private sealed class People(PersonReading? reading = null, PeopleReading? list = null) : IVisiblePeople
    {
        public List<(PeopleFilter Filter, RankedRequest Page)> Asked { get; } = [];

        public List<Guid> Opened { get; } = [];

        public Task<PeopleReading> BrowseAsync(Guid userId, PeopleFilter filter, RankedRequest page,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Assert.Equal(Account, userId);
            Asked.Add((filter, page));
            return Task.FromResult(list ?? new PeopleReading.Found(new RankedPage<PersonCard>([], null)));
        }

        public Task<PeopleReading> BrowseUndecidedAsync(Guid userId, PeopleFilter filter, RankedRequest page,
            DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PersonReading> OpenAsync(Guid userId, Guid otherId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Opened.Add(otherId);
            return Task.FromResult(reading ?? new PersonReading.NotFound());
        }

        public List<string> Named { get; } = [];

        public Task<PersonReading> OpenAsync(Guid userId, Username username, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Named.Add(username.Value);
            return Task.FromResult(reading ?? new PersonReading.NotFound());
        }
    }

    private sealed class Requests(ReceivedRequest? received = null) : IConnections
    {
        public List<Guid> Asked { get; } = [];

        public Task<ReceivedRequest?> FindReceivedAsync(Guid userId, Guid requestId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Assert.Equal(Account, userId);
            Asked.Add(requestId);
            return Task.FromResult(received);
        }

        public Task<RequestSending> SendAsync(Guid userId, Guid otherId, Introduction? introduction, DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RequestAnswer> CloseAsync(Guid userId, Guid requestId, RequestAction action, DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RequestClosing> RemoveAsync(Guid userId, Guid connectionId, DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Page<WaitingRequest>?> ListRequestsAsync(Guid userId, RequestDirection direction, PageRequest page,
            DateTimeOffset now, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Page<ConnectedPerson>?> ListAsync(Guid userId, PageRequest page,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class Limits(TimeSpan? wait) : ISharedRateLimits
    {
        public Task<TimeSpan?> TryAcquireAsync(SharedLimit limit, string partition,
            CancellationToken cancellationToken) => Task.FromResult(wait);

        public Task<SharedLimitUsage> AcquireAsync(SharedLimit limit, string partition,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task ResetAsync(SharedLimit limit, string partition, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private static Task<BrowsePeopleResult> BrowseAsync(People people, BrowsePeopleCommand? command = null,
        CurrentCaller? caller = null, bool open = true, TimeSpan? wait = null) =>
        new BrowsePeopleHandler(caller ?? Caller, open ? new Switches(DiscoveryFeature.People) : new Switches(), people,
            new Limits(wait), Clock).HandleAsync(command ?? new BrowsePeopleCommand(), CancellationToken.None);

    private static Task<GetPersonResult> OpenAsync(People people, CurrentCaller? caller = null, bool open = true,
        TimeSpan? wait = null, Requests? requests = null) =>
        new GetPersonHandler(caller ?? Caller, open ? new Switches(DiscoveryFeature.People) : new Switches(), people,
            requests ?? new Requests(), new Limits(wait), Clock).HandleAsync(Other, CancellationToken.None);

    [Fact]
    public async Task TheFilterReachesTheListAsync()
    {
        var people = new People();
        Assert.IsType<BrowsePeopleResult.Found>(await BrowseAsync(people,
            new BrowsePeopleCommand(["study"], ["music"], "np-kaski-pokhara", 20, 30, ["nepali"], null, 5)));
        var (filter, page) = Assert.Single(people.Asked);
        Assert.Equal([Intent.Study], filter.Intents);
        Assert.Equal(["music"], filter.Interests);
        Assert.Equal("np-kaski-pokhara", filter.AreaCode);
        Assert.Equal((20, 30), (filter.MinAge, filter.MaxAge));
        Assert.Equal(["nepali"], filter.Languages);
        Assert.Equal(new RankedRequest(0, 5), page);
        Assert.IsType<BrowsePeopleResult.NotEligible>(
            await BrowseAsync(new People(list: new PeopleReading.NotEligible())));
        Assert.Equal(["area", "bio"], Assert.IsType<BrowsePeopleResult.Incomplete>(await BrowseAsync(
            new People(list: new PeopleReading.Incomplete([ProfileField.Area, ProfileField.Bio])))).Missing);
    }

    [Fact]
    public async Task AWrongQuestionIsNotAskedAsync()
    {
        var people = new People();
        Assert.IsType<BrowsePeopleResult.Forbidden>(await BrowseAsync(people, caller: Outsider));
        Assert.IsType<BrowsePeopleResult.NotFound>(await BrowseAsync(people, open: false));
        Assert.IsType<BrowsePeopleResult.Invalid>(await BrowseAsync(people, new BrowsePeopleCommand(["dating"])));
        Assert.IsType<BrowsePeopleResult.Invalid>(await BrowseAsync(people, new BrowsePeopleCommand(Limit: 51)));
        Assert.IsType<BrowsePeopleResult.Invalid>(await BrowseAsync(people, new BrowsePeopleCommand(Cursor: "x")));
        Assert.Empty(people.Asked);

        Assert.IsType<GetPersonResult.Forbidden>(await OpenAsync(people, Outsider));
        Assert.IsType<GetPersonResult.NotFound>(await OpenAsync(people, open: false));
        Assert.Empty(people.Opened);
    }

    private static Task<GetPersonResult> FindAsync(People people, string? username, CurrentCaller? caller = null,
        bool open = true, TimeSpan? wait = null, Requests? requests = null) =>
        new FindPersonByUsernameHandler(caller ?? Caller,
            open ? new Switches(DiscoveryFeature.People) : new Switches(), people,
            requests ?? new Requests(), new Limits(wait), Clock)
            .HandleAsync(username, CancellationToken.None);

    [Fact]
    public async Task AUsernameIsLookedUpOnlyWhenItCanBeOneAsync()
    {
        var people = new People();
        Assert.IsType<GetPersonResult.NotFound>(await FindAsync(people, "Sita.Rai"));
        Assert.Equal(["sita.rai"], people.Named);
        foreach (var never in new[] { null, "", "ab", "sita%", "@sita", "सीता", new string('a', 31), "support" })
        {
            Assert.IsType<GetPersonResult.NotFound>(await FindAsync(people, never));
        }

        Assert.IsType<GetPersonResult.Forbidden>(await FindAsync(people, "sita", Outsider));
        Assert.IsType<GetPersonResult.NotFound>(await FindAsync(people, "sita", open: false));

        // The limit comes first, also for something that is no username.
        Assert.IsType<GetPersonResult.LimitReached>(await FindAsync(people, "%", wait: TimeSpan.FromMinutes(5)));
        Assert.Single(people.Named);
        Assert.IsType<GetPersonResult.NotEligible>(
            await FindAsync(new People(new PersonReading.NotEligible()), "sita"));
        Assert.Equal(["bio"], Assert.IsType<GetPersonResult.Incomplete>(
            await FindAsync(new People(new PersonReading.Incomplete([ProfileField.Bio])), "sita")).Missing);
    }

    private static PersonProfile Profile(PersonContact contact) => new(new PersonCard(Other, "Bikash", "bikash", null,
        new AreaChoice("a", "A", "A", "municipality", "D", "D", "P", "P"), new AreaDistance(true, null), [], [], null,
        contact), "Hello", [], [], []);

    [Fact]
    public async Task AReceivedRequestComesWithTheProfileAsync()
    {
        var received = new ReceivedRequest("Namaste!", RegistrationFakes.Now);
        var requests = new Requests(received);
        var requestId = Guid.NewGuid();
        var people = new People(new PersonReading.Found(Profile(new PersonContact("request_received", requestId))));
        Assert.Same(received,
            Assert.IsType<GetPersonResult.Found>(await OpenAsync(people, requests: requests)).Request);
        Assert.Same(received,
            Assert.IsType<GetPersonResult.Found>(await FindAsync(people, "bikash", requests: requests)).Request);
        Assert.Equal([requestId, requestId], requests.Asked);

        // Nothing is asked about any other state.
        foreach (var state in new[] { "request_sent", "connected" })
        {
            people = new People(new PersonReading.Found(Profile(new PersonContact(state, requestId))));
            Assert.Null(Assert.IsType<GetPersonResult.Found>(await OpenAsync(people, requests: requests)).Request);
        }

        Assert.Equal(2, requests.Asked.Count);
    }

    [Fact]
    public async Task ProfileOutcomesAreMappedAsync()
    {
        var profile = Profile(new PersonContact("none", null));
        Assert.Same(profile,
            Assert.IsType<GetPersonResult.Found>(await OpenAsync(new People(new PersonReading.Found(profile)))).Person);
        Assert.IsType<GetPersonResult.NotFound>(await OpenAsync(new People(new PersonReading.NotFound())));
        Assert.Equal(["bio"], Assert.IsType<GetPersonResult.Incomplete>(
            await OpenAsync(new People(new PersonReading.Incomplete([ProfileField.Bio])))).Missing);
        Assert.IsType<GetPersonResult.NotEligible>(await OpenAsync(new People(new PersonReading.NotEligible())));
    }

    [Fact]
    public async Task ACopierIsStoppedBeforeAnythingIsReadAsync()
    {
        var people = new People(new PersonReading.NotFound());
        var refused = Assert.IsType<GetPersonResult.LimitReached>(
            await OpenAsync(people, wait: TimeSpan.FromMinutes(5)));
        Assert.Equal(TimeSpan.FromMinutes(5), refused.RetryAfter);
        Assert.Empty(people.Opened);

        var list = Assert.IsType<BrowsePeopleResult.LimitReached>(
            await BrowseAsync(people, wait: TimeSpan.FromMinutes(5)));
        Assert.Equal(TimeSpan.FromMinutes(5), list.RetryAfter);
        Assert.Empty(people.Asked);
    }

    [Fact]
    public void ARankedListEndsAtItsDepth()
    {
        var first = RankedRequest.TryCreate(null, null);
        Assert.Equal(new RankedRequest(0, PageRequest.DefaultLimit), first);
        var page = new RankedRequest(0, 2).ToPage([1, 2, 3]);
        Assert.Equal([1, 2], page.Items);
        Assert.Equal(new RankedRequest(2, 2), RankedRequest.TryCreate(page.NextCursor, 2));
        Assert.Null(new RankedRequest(2, 2).ToPage([3, 4]).NextCursor);

        int[] many = [.. Enumerable.Range(0, 51)];
        Assert.NotNull(new RankedRequest(900, 50).ToPage(many).NextCursor);
        Assert.Null(new RankedRequest(RankedRequest.Depth - 50, 50).ToPage(many).NextCursor);

        // Nothing before the start or beyond the end can be asked for: 0, -1 and 1000 as the cursor writes them.
        foreach (var cursor in new[] { "", "x", "AAAAAA", "_____w", "AAAD6A", "AAAAAgA", "AAAA=A" })
        {
            Assert.Null(RankedRequest.TryCreate(cursor, null));
        }

        Assert.Null(RankedRequest.TryCreate(null, 0));
        Assert.Null(RankedRequest.TryCreate(null, 51));
    }
}
