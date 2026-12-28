using WeCan.Application.Features.Connections.Connections;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Now.AcceptNowInvitation;
using WeCan.Application.Features.Now.BrowseNowSessions;
using WeCan.Application.Features.Now.CancelNowInvitation;
using WeCan.Application.Features.Now.DeclineNowInvitation;
using WeCan.Application.Features.Now.EndNowSession;
using WeCan.Application.Features.Now.ExtendNowSession;
using WeCan.Application.Features.Now.GetNowInvitation;
using WeCan.Application.Features.Now.GetNowSession;
using WeCan.Application.Features.Now.GetOwnNow;
using WeCan.Application.Features.Now.Invitations;
using WeCan.Application.Features.Now.ListNowInvitations;
using WeCan.Application.Features.Now.PauseNowSession;
using WeCan.Application.Features.Now.ResumeNowSession;
using WeCan.Application.Features.Now.SendNowInvitation;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.Now.StartNowSession;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Now;
using WeCan.Domain.Features.Profiles;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class NowHandlerTests
{
    private static readonly Guid Account = Guid.Parse("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Record = Guid.Parse("1b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly CurrentCaller Caller = new(new CallerIdentity.Account(Account, Guid.NewGuid()));
    private static readonly CurrentCaller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));
    private static readonly StartNowSessionCommand Valid = new(60, ["study"], "music", "Hello", null, "nearby");

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Rules(bool open = true, bool allows = true) : IFeatureSwitches, IPublicTextFilter
    {
        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(
                open ? new HashSet<DiscoveryFeature> { DiscoveryFeature.Now } : []);

        public Task<bool> AllowsAsync(string text, CancellationToken cancellationToken) => Task.FromResult(allows);
    }

    private sealed class Records(NowStarting? starting = null, NowChange change = NowChange.Done,
        NowReading? reading = null, InvitationSending? sending = null,
        InvitationClosing closing = InvitationClosing.Done, bool eligible = true, NowExtending? extending = null,
        NowOpening? opening = null, InvitationOpening? invitation = null) : INowSessions, INowInvitations
    {
        public List<string> Calls { get; } = [];

        public Task<NowStarting> StartAsync(Guid userId, NowPlan plan, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add("start " + (plan.Note?.Value ?? "nothing"));
            return Task.FromResult(starting ?? new NowStarting.Started(Record, now));
        }

        public Task<OwnNow?> ReadOwnAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(eligible ? new OwnNow(null, null, 20) : null);

        public Task<NowChange> ChangeAsync(Guid userId, Guid sessionId, NowAction action, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add(action.ToString());
            return Task.FromResult(change);
        }

        public Task<NowReading> BrowseAsync(Guid userId, PageRequest page, DateTimeOffset now,
            CancellationToken cancellationToken) =>
            Task.FromResult(reading ?? new NowReading.Found(new Page<NowCard>([], null)));

        public Task<NowExtending> ExtendAsync(Guid userId, Guid sessionId, int minutes, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add("extend " + minutes);
            return Task.FromResult(extending ?? new NowExtending.Extended(now));
        }

        Task<NowOpening> INowSessions.OpenAsync(Guid userId, Guid sessionId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add("open session");
            return Task.FromResult(opening ?? new NowOpening.NotFound());
        }

        Task<InvitationOpening> INowInvitations.OpenAsync(Guid userId, Guid invitationId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add("open invitation");
            return Task.FromResult(invitation ?? new InvitationOpening.NotFound());
        }

        public Task<int> KeepTimeAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<InvitationSending> SendAsync(Guid userId, Guid sessionId, NowNote? note, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add("invite " + (note?.Value ?? "nothing"));
            return Task.FromResult(sending ?? new InvitationSending.Sent(Record));
        }

        public Task<InvitationAnswer> AnswerAsync(Guid userId, Guid invitationId, InvitationAction action,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls.Add(action.ToString());
            return Task.FromResult(new InvitationAnswer(closing,
                action is InvitationAction.Accept && closing is InvitationClosing.Done ? Record : null));
        }

        public Task<Page<NowInvitation>?> ListAsync(Guid userId, RequestDirection direction, PageRequest page,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls.Add(direction.ToString());
            return Task.FromResult(eligible ? new Page<NowInvitation>([], null) : null);
        }
    }

    private static Task<StartNowSessionResult> StartAsync(Records records, StartNowSessionCommand? command = null,
        Rules? rules = null)
    {
        rules ??= new Rules();
        return new StartNowSessionHandler(Caller, rules, rules, records, Clock)
            .HandleAsync(command ?? Valid, CancellationToken.None);
    }

    private static Task<SendNowInvitationResult> InviteAsync(Records records, string? note = null, Rules? rules = null)
    {
        rules ??= new Rules();
        return new SendNowInvitationHandler(Caller, rules, rules, records, Clock)
            .HandleAsync(Record, note, CancellationToken.None);
    }

    [Fact]
    public async Task StartOutcomesAreMappedAsync()
    {
        Assert.IsType<StartNowSessionResult.Started>(await StartAsync(new Records()));
        Assert.Equal("category", Assert.IsType<StartNowSessionResult.Invalid>(
            await StartAsync(new Records(new NowStarting.UnknownCategory()))).Field);
        Assert.Equal("areaCode", Assert.IsType<StartNowSessionResult.Invalid>(
            await StartAsync(new Records(new NowStarting.UnknownArea()))).Field);
        Assert.Equal(["photo"], Assert.IsType<StartNowSessionResult.Incomplete>(
            await StartAsync(new Records(new NowStarting.Incomplete([ProfileField.Photo])))).Missing);
        Assert.IsType<StartNowSessionResult.AlreadyActive>(
            await StartAsync(new Records(new NowStarting.AlreadyActive(Record))));
        Assert.IsType<StartNowSessionResult.CallerHidden>(
            await StartAsync(new Records(new NowStarting.CallerHidden())));
        Assert.IsType<StartNowSessionResult.NotEligible>(
            await StartAsync(new Records(new NowStarting.NotEligible())));
    }

    [Fact]
    public async Task AWrongStartReachesNothingAsync()
    {
        var records = new Records();
        foreach (var (field, command) in new (string, StartNowSessionCommand)[]
                 {
                     ("minutes", Valid with { Minutes = 61 }), ("intents", Valid with { Intents = null }),
                     ("intents", Valid with { Intents = [] }), ("intents", Valid with { Intents = [null] }),
                     ("category", Valid with { Category = "" }), ("note", Valid with { Note = "a\0b" }),
                     ("areaCode", Valid with { AreaCode = "Pokhara" }), ("audience", Valid with { Audience = null })
                 })
        {
            Assert.Equal(field, Assert.IsType<StartNowSessionResult.Invalid>(await StartAsync(records, command)).Field);
        }

        Assert.IsType<StartNowSessionResult.ContactDetails>(
            await StartAsync(records, Valid with { Note = "9841234567" }));
        Assert.IsType<StartNowSessionResult.TextNotAllowed>(await StartAsync(records, rules: new Rules(allows: false)));
        Assert.Empty(records.Calls);

        // Blank words are no note, and the filter is not asked about them.
        await StartAsync(records, Valid with { Note = "  " }, new Rules(allows: false));
        Assert.Equal(["start nothing"], records.Calls);
    }

    [Theory]
    [InlineData(NowChange.Done, "Paused", "Shown", "Closed")]
    [InlineData(NowChange.Ended, "Ended", "Ended", null)]
    [InlineData(NowChange.Matched, "Matched", null, null)]
    [InlineData(NowChange.NotFound, "NotFound", "NotFound", "NotFound")]
    [InlineData(NowChange.NotEligible, "NotEligible", "NotEligible", "NotEligible")]
    public async Task ChangesAreMappedAsync(NowChange change, string paused, string? shown, string? ended)
    {
        var records = new Records(change: change);
        var rules = new Rules();
        Assert.Equal(paused, (await new PauseNowSessionHandler(Caller, rules, records, Clock)
            .HandleAsync(Record, default)).GetType().Name);
        if (shown is not null)
        {
            Assert.Equal(shown, (await new ResumeNowSessionHandler(Caller, rules, records, Clock)
                .HandleAsync(Record, default)).GetType().Name);
        }

        if (ended is not null)
        {
            Assert.Equal(ended, (await new EndNowSessionHandler(Caller, rules, records, Clock)
                .HandleAsync(Record, default)).GetType().Name);
        }
    }

    [Fact]
    public async Task ALongerSessionIsMappedAsync()
    {
        var rules = new Rules();
        Task<ExtendNowSessionResult> ExtendAsync(Records records, int minutes = 90) =>
            new ExtendNowSessionHandler(Caller, rules, records, Clock).HandleAsync(Record, minutes, default);
        foreach (var (extending, expected) in new (NowExtending, Type)[]
                 {
                     (new NowExtending.Extended(Clock.GetUtcNow()), typeof(ExtendNowSessionResult.Extended)),
                     (new NowExtending.NotLonger(), typeof(ExtendNowSessionResult.NotLonger)),
                     (new NowExtending.Ended(), typeof(ExtendNowSessionResult.Ended)),
                     (new NowExtending.NotFound(), typeof(ExtendNowSessionResult.NotFound)),
                     (new NowExtending.NotEligible(), typeof(ExtendNowSessionResult.NotEligible))
                 })
        {
            Assert.IsType(expected, await ExtendAsync(new Records(extending: extending)));
        }

        // A length that no session can have reaches nothing.
        var untouched = new Records();
        foreach (var minutes in new[] { 0, 45, 150, int.MaxValue })
        {
            Assert.IsType<ExtendNowSessionResult.Invalid>(await ExtendAsync(untouched, minutes));
        }

        Assert.Empty(untouched.Calls);
    }

    [Fact]
    public async Task OpeningIsMappedAsync()
    {
        var rules = new Rules();
        foreach (var (opening, expected) in new (NowOpening, Type)[]
                 {
                     (new NowOpening.Incomplete([ProfileField.Bio]), typeof(GetNowSessionResult.Incomplete)),
                     (new NowOpening.NotFound(), typeof(GetNowSessionResult.NotFound)),
                     (new NowOpening.NotEligible(), typeof(GetNowSessionResult.NotEligible))
                 })
        {
            Assert.IsType(expected, await new GetNowSessionHandler(Caller, rules, new Records(opening: opening), Clock)
                .HandleAsync(Record, default));
        }

        foreach (var (opening, expected) in new (InvitationOpening, Type)[]
                 {
                     (new InvitationOpening.NotFound(), typeof(GetNowInvitationResult.NotFound)),
                     (new InvitationOpening.NotEligible(), typeof(GetNowInvitationResult.NotEligible))
                 })
        {
            Assert.IsType(expected, await new GetNowInvitationHandler(Caller, rules,
                new Records(invitation: opening), Clock).HandleAsync(Record, default));
        }
    }

    [Fact]
    public async Task InvitingIsMappedAsync()
    {
        Assert.IsType<SendNowInvitationResult.Sent>(await InviteAsync(new Records(), "Hello"));
        foreach (var (sending, expected) in new (InvitationSending, Type)[]
                 {
                     (new InvitationSending.AlreadyInvited(), typeof(SendNowInvitationResult.AlreadyInvited)),
                     (new InvitationSending.SessionEnded(), typeof(SendNowInvitationResult.SessionEnded)),
                     (new InvitationSending.SessionHidden(), typeof(SendNowInvitationResult.SessionHidden)),
                     (new InvitationSending.Incomplete([]), typeof(SendNowInvitationResult.Incomplete)),
                     (new InvitationSending.CallerHidden(), typeof(SendNowInvitationResult.CallerHidden)),
                     (new InvitationSending.NotFound(), typeof(SendNowInvitationResult.NotFound)),
                     (new InvitationSending.LimitReached(TimeSpan.FromHours(1)),
                         typeof(SendNowInvitationResult.LimitReached)),
                     (new InvitationSending.NotEligible(), typeof(SendNowInvitationResult.NotEligible))
                 })
        {
            Assert.IsType(expected, await InviteAsync(new Records(sending: sending)));
        }

        var records = new Records();
        Assert.IsType<SendNowInvitationResult.InvalidNote>(await InviteAsync(records, new string('a', 141)));
        Assert.IsType<SendNowInvitationResult.TextNotAllowed>(
            await InviteAsync(records, "rude", new Rules(allows: false)));
        Assert.Empty(records.Calls);
        await InviteAsync(records, " ", new Rules(allows: false));
        Assert.Equal(["invite nothing"], records.Calls);
    }

    [Theory]
    [InlineData(InvitationClosing.Done, "Accepted", "Declined", "Cancelled")]
    [InlineData(InvitationClosing.Closed, "Closed", "Closed", "Closed")]
    [InlineData(InvitationClosing.SessionEnded, "SessionEnded", "SessionEnded", "SessionEnded")]
    [InlineData(InvitationClosing.SessionPaused, "SessionPaused", null, null)]
    [InlineData(InvitationClosing.SessionMatched, "SessionMatched", null, null)]
    [InlineData(InvitationClosing.NotFound, "NotFound", "NotFound", "NotFound")]
    [InlineData(InvitationClosing.NotEligible, "NotEligible", "NotEligible", "NotEligible")]
    public async Task AnswersAreMappedAsync(InvitationClosing closing, string accepted, string? declined,
        string? cancelled)
    {
        var records = new Records(closing: closing);
        var rules = new Rules();
        Assert.Equal(accepted, (await new AcceptNowInvitationHandler(Caller, rules, records, Clock)
            .HandleAsync(Record, default)).GetType().Name);
        if (declined is null)
        {
            return;
        }

        Assert.Equal(declined, (await new DeclineNowInvitationHandler(Caller, rules, records, Clock)
            .HandleAsync(Record, default)).GetType().Name);
        Assert.Equal(cancelled, (await new CancelNowInvitationHandler(Caller, rules, records, Clock)
            .HandleAsync(Record, default)).GetType().Name);
        Assert.Equal(["Accept", "Decline", "Cancel"], records.Calls);
    }

    [Fact]
    public async Task ListsCheckWhatTheAppSentAsync()
    {
        var records = new Records();
        var rules = new Rules();
        Task<ListNowInvitationsResult> ListAsync(string? direction, int? limit = null, Records? from = null) =>
            new ListNowInvitationsHandler(Caller, rules, from ?? records, Clock)
                .HandleAsync(direction, null, limit, default);
        Assert.IsType<ListNowInvitationsResult.Found>(await ListAsync("received"));
        Assert.IsType<ListNowInvitationsResult.Found>(await ListAsync("sent"));
        Assert.IsType<ListNowInvitationsResult.Invalid>(await ListAsync("Sent"));
        Assert.IsType<ListNowInvitationsResult.Invalid>(await ListAsync("sent", 51));
        Assert.IsType<ListNowInvitationsResult.NotEligible>(await ListAsync("sent", from: new Records(eligible: false)));
        Assert.Equal(["Received", "Sent"], records.Calls);

        Task<BrowseNowSessionsResult> BrowseAsync(Records from, int? limit = null) =>
            new BrowseNowSessionsHandler(Caller, rules, from, Clock).HandleAsync(null, limit, default);
        Assert.IsType<BrowseNowSessionsResult.Found>(await BrowseAsync(records));
        Assert.IsType<BrowseNowSessionsResult.Invalid>(await BrowseAsync(records, 0));
        Assert.Equal(["bio"], Assert.IsType<BrowseNowSessionsResult.Incomplete>(
            await BrowseAsync(new Records(reading: new NowReading.Incomplete([ProfileField.Bio])))).Missing);
        Assert.IsType<BrowseNowSessionsResult.NotEligible>(
            await BrowseAsync(new Records(reading: new NowReading.NotEligible())));

        Task<GetOwnNowResult> OwnAsync(Records from) =>
            new GetOwnNowHandler(Caller, rules, from, Clock).HandleAsync(default);
        Assert.IsType<GetOwnNowResult.Found>(await OwnAsync(records));
        Assert.IsType<GetOwnNowResult.NotEligible>(await OwnAsync(new Records(eligible: false)));
    }

    [Theory]
    [InlineData(false, "NotFound")]
    [InlineData(true, "Forbidden")]
    public async Task NothingHappensWhileSwitchedOffOrForAnotherIdentityAsync(bool outsider, string expected)
    {
        var records = new Records();
        var rules = new Rules(open: outsider);
        var caller = outsider ? Outsider : Caller;
        object[] results =
        [
            await new StartNowSessionHandler(caller, rules, rules, records, Clock).HandleAsync(Valid, default),
            await new GetOwnNowHandler(caller, rules, records, Clock).HandleAsync(default),
            await new BrowseNowSessionsHandler(caller, rules, records, Clock).HandleAsync(null, null, default),
            await new GetNowSessionHandler(caller, rules, records, Clock).HandleAsync(Record, default),
            await new GetNowInvitationHandler(caller, rules, records, Clock).HandleAsync(Record, default),
            await new ExtendNowSessionHandler(caller, rules, records, Clock).HandleAsync(Record, 60, default),
            await new PauseNowSessionHandler(caller, rules, records, Clock).HandleAsync(Record, default),
            await new ResumeNowSessionHandler(caller, rules, records, Clock).HandleAsync(Record, default),
            await new EndNowSessionHandler(caller, rules, records, Clock).HandleAsync(Record, default),
            await new SendNowInvitationHandler(caller, rules, rules, records, Clock).HandleAsync(Record, null, default),
            await new ListNowInvitationsHandler(caller, rules, records, Clock).HandleAsync("sent", null, null, default),
            await new AcceptNowInvitationHandler(caller, rules, records, Clock).HandleAsync(Record, default),
            await new DeclineNowInvitationHandler(caller, rules, records, Clock).HandleAsync(Record, default),
            await new CancelNowInvitationHandler(caller, rules, records, Clock).HandleAsync(Record, default)
        ];
        Assert.All(results, result => Assert.Equal(expected, result.GetType().Name));
        Assert.Empty(records.Calls);
    }
}
