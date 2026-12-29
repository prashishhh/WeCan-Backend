using WeCan.Application.Features.Connections.AcceptConnectionRequest;
using WeCan.Application.Features.Connections.CancelConnectionRequest;
using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Connections.DeclineConnectionRequest;
using WeCan.Application.Features.Connections.ListConnectionRequests;
using WeCan.Application.Features.Connections.ListConnections;
using WeCan.Application.Features.Connections.RemoveConnection;
using WeCan.Application.Features.Connections.SendConnectionRequest;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Connections;
using WeCan.Domain.Features.Discovery;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class ConnectionHandlerTests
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

    private sealed class Rules(bool open = true, bool allows = true) : IFeatureSwitches, IPublicTextFilter
    {
        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(
                open ? new HashSet<DiscoveryFeature> { DiscoveryFeature.People } : []);

        public Task<bool> AllowsAsync(string text, CancellationToken cancellationToken) => Task.FromResult(allows);
    }

    private sealed class Connections(RequestSending? sending = null, RequestClosing closing = RequestClosing.Done,
        bool eligible = true) : IConnections
    {
        public List<string> Calls { get; } = [];

        public Task<RequestSending> SendAsync(Guid userId, Guid otherId, Introduction? introduction,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls.Add("send " + (introduction?.Value ?? "nothing"));
            return Task.FromResult(sending ?? new RequestSending.Sent(Guid.NewGuid(), now));
        }

        public Task<RequestAnswer> CloseAsync(Guid userId, Guid requestId, RequestAction action, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add(action.ToString());
            return Task.FromResult(new RequestAnswer(closing,
                action is RequestAction.Accept && closing is RequestClosing.Done ? Other : null));
        }

        public Task<RequestClosing> RemoveAsync(Guid userId, Guid connectionId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add("remove");
            return Task.FromResult(closing);
        }

        public Task<Page<WaitingRequest>?> ListRequestsAsync(Guid userId, RequestDirection direction,
            PageRequest page, DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls.Add(direction.ToString());
            return Task.FromResult(eligible ? new Page<WaitingRequest>([], null) : null);
        }

        public Task<ReceivedRequest?> FindReceivedAsync(Guid userId, Guid requestId, DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Page<ConnectedPerson>?> ListAsync(Guid userId, PageRequest page,
            CancellationToken cancellationToken) =>
            Task.FromResult(eligible ? new Page<ConnectedPerson>([], null) : null);

        public Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);
    }

    private static Task<SendConnectionRequestResult> SendAsync(Connections connections, string? words = null,
        Rules? rules = null, CurrentCaller? caller = null, Guid? other = null)
    {
        rules ??= new Rules();
        return new SendConnectionRequestHandler(caller ?? Caller, rules, rules, connections, Clock)
            .HandleAsync(other ?? Other, words, CancellationToken.None);
    }

    [Fact]
    public async Task SendOutcomesAreMappedAsync()
    {
        Assert.IsType<SendConnectionRequestResult.Sent>(await SendAsync(new Connections()));
        foreach (var (sending, expected) in new (RequestSending, Type)[]
                 {
                     (new RequestSending.AlreadyWaiting(Other, RequestDirection.Received),
                         typeof(SendConnectionRequestResult.AlreadyWaiting)),
                     (new RequestSending.AlreadyConnected(Other), typeof(SendConnectionRequestResult.AlreadyConnected)),
                     (new RequestSending.CallerHidden(), typeof(SendConnectionRequestResult.CallerHidden)),
                     (new RequestSending.NotFound(), typeof(SendConnectionRequestResult.NotFound)),
                     (new RequestSending.TooSoon(), typeof(SendConnectionRequestResult.TooSoon)),
                     (new RequestSending.LimitReached(TimeSpan.FromHours(1)),
                         typeof(SendConnectionRequestResult.LimitReached)),
                     (new RequestSending.NotEligible(), typeof(SendConnectionRequestResult.NotEligible))
                 })
        {
            Assert.IsType(expected, await SendAsync(new Connections(sending)));
        }
    }

    [Fact]
    public async Task AWrongRequestIsNotSentAsync()
    {
        var connections = new Connections();
        Assert.IsType<SendConnectionRequestResult.Forbidden>(await SendAsync(connections, caller: Outsider));
        Assert.IsType<SendConnectionRequestResult.NotFound>(await SendAsync(connections, rules: new Rules(open: false)));
        Assert.IsType<SendConnectionRequestResult.Oneself>(await SendAsync(connections, other: Account));
        Assert.IsType<SendConnectionRequestResult.InvalidIntroduction>(
            await SendAsync(connections, new string('a', 201)));
        foreach (var words in new[] { "Call me on 9841234567", "asha@example.com", "See https://example.com/asha" })
        {
            Assert.IsType<SendConnectionRequestResult.ContactDetails>(await SendAsync(connections, words));
        }

        Assert.IsType<SendConnectionRequestResult.TextNotAllowed>(
            await SendAsync(connections, "rude", new Rules(allows: false)));
        Assert.Empty(connections.Calls);

        // Blank words are no introduction, and the filter is not asked about them.
        await SendAsync(connections, "  ", new Rules(allows: false));
        Assert.Equal(["send nothing"], connections.Calls);
    }

    [Theory]
    [InlineData(RequestClosing.Done, "Accepted", "Declined", "Cancelled")]
    [InlineData(RequestClosing.Closed, "Closed", "Closed", "Closed")]
    [InlineData(RequestClosing.NotFound, "NotFound", "NotFound", "NotFound")]
    [InlineData(RequestClosing.NotEligible, "NotEligible", "NotEligible", "NotEligible")]
    public async Task AnswersAreMappedAsync(RequestClosing closing, string accepted, string declined, string cancelled)
    {
        var connections = new Connections(closing: closing);
        Assert.Equal(accepted, (await new AcceptConnectionRequestHandler(Caller, connections, Clock)
            .HandleAsync(Other, CancellationToken.None)).GetType().Name);
        Assert.Equal(declined, (await new DeclineConnectionRequestHandler(Caller, connections, Clock)
            .HandleAsync(Other, CancellationToken.None)).GetType().Name);
        Assert.Equal(cancelled, (await new CancelConnectionRequestHandler(Caller, connections, Clock)
            .HandleAsync(Other, CancellationToken.None)).GetType().Name);
        Assert.Equal(["Accept", "Decline", "Cancel"], connections.Calls);
    }

    [Fact]
    public async Task RemovalOutcomesAreMappedAsync()
    {
        static Task<RemoveConnectionResult> RemoveAsync(RequestClosing closing) =>
            new RemoveConnectionHandler(Caller, new Connections(closing: closing), Clock)
                .HandleAsync(Other, CancellationToken.None);
        Assert.IsType<RemoveConnectionResult.Removed>(await RemoveAsync(RequestClosing.Done));
        Assert.IsType<RemoveConnectionResult.NotFound>(await RemoveAsync(RequestClosing.NotFound));
        Assert.IsType<RemoveConnectionResult.NotEligible>(await RemoveAsync(RequestClosing.NotEligible));
    }

    [Fact]
    public async Task ListsCheckWhatTheAppSentAsync()
    {
        var connections = new Connections();
        Task<ListConnectionRequestsResult> RequestsAsync(string? direction, int? limit = null) =>
            new ListConnectionRequestsHandler(Caller, connections, Clock)
                .HandleAsync(direction, null, limit, CancellationToken.None);
        Assert.IsType<ListConnectionRequestsResult.Found>(await RequestsAsync("received"));
        Assert.IsType<ListConnectionRequestsResult.Found>(await RequestsAsync("sent"));
        Assert.IsType<ListConnectionRequestsResult.Invalid>(await RequestsAsync("Sent"));
        Assert.IsType<ListConnectionRequestsResult.Invalid>(await RequestsAsync(null));
        Assert.IsType<ListConnectionRequestsResult.Invalid>(await RequestsAsync("sent", 51));
        Assert.Equal(["Received", "Sent"], connections.Calls);

        Task<ListConnectionsResult> ListAsync(Connections from, int? limit = null) =>
            new ListConnectionsHandler(Caller, from).HandleAsync(null, limit, CancellationToken.None);
        Assert.IsType<ListConnectionsResult.Found>(await ListAsync(connections));
        Assert.IsType<ListConnectionsResult.Invalid>(await ListAsync(connections, 0));
        Assert.IsType<ListConnectionsResult.NotEligible>(await ListAsync(new Connections(eligible: false)));
    }

    [Fact]
    public async Task AnotherIdentityChangesNothingAsync()
    {
        var connections = new Connections();
        Assert.IsType<AcceptConnectionRequestResult.Forbidden>(
            await new AcceptConnectionRequestHandler(Outsider, connections, Clock).HandleAsync(Other, default));
        Assert.IsType<DeclineConnectionRequestResult.Forbidden>(
            await new DeclineConnectionRequestHandler(Outsider, connections, Clock).HandleAsync(Other, default));
        Assert.IsType<CancelConnectionRequestResult.Forbidden>(
            await new CancelConnectionRequestHandler(Outsider, connections, Clock).HandleAsync(Other, default));
        Assert.IsType<RemoveConnectionResult.Forbidden>(
            await new RemoveConnectionHandler(Outsider, connections, Clock).HandleAsync(Other, default));
        Assert.IsType<ListConnectionsResult.Forbidden>(
            await new ListConnectionsHandler(Outsider, connections).HandleAsync(null, null, default));
        Assert.IsType<ListConnectionRequestsResult.Forbidden>(
            await new ListConnectionRequestsHandler(Outsider, connections, Clock).HandleAsync("sent", null, null, default));
        Assert.Empty(connections.Calls);
    }
}
