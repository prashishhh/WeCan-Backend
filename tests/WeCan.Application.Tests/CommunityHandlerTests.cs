using WeCan.Application.Features.Communities.AcceptCommunityMember;
using WeCan.Application.Features.Communities.BrowseCommunities;
using WeCan.Application.Features.Communities.ChangeCommunityRole;
using WeCan.Application.Features.Communities.CloseCommunity;
using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Communities.CreateCommunity;
using WeCan.Application.Features.Communities.DeclineCommunityMember;
using WeCan.Application.Features.Communities.GetCommunity;
using WeCan.Application.Features.Communities.InviteToCommunity;
using WeCan.Application.Features.Communities.JoinCommunity;
using WeCan.Application.Features.Communities.LeaveCommunity;
using WeCan.Application.Features.Communities.ListCommunityMembers;
using WeCan.Application.Features.Communities.Members;
using WeCan.Application.Features.Communities.RemoveCommunityMember;
using WeCan.Application.Features.Communities.SubmitCommunity;
using WeCan.Application.Features.Communities.TransferCommunity;
using WeCan.Application.Features.Communities.UpdateCommunity;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Plans;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Discovery;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class CommunityHandlerTests
{
    private static readonly Guid Account = Guid.Parse("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Record = Guid.Parse("1b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly CurrentCaller Caller = new(new CallerIdentity.Account(Account, Guid.NewGuid()));
    private static readonly CurrentCaller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));
    private static readonly CommunityCommand Valid = new("Walkers", "We walk", "Be kind", "walking", "local",
        "np-kaski-pokhara", "public", "open");

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Rules(bool open = true, bool allows = true) : IFeatureSwitches, IPublicTextFilter
    {
        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(
                open ? new HashSet<DiscoveryFeature> { DiscoveryFeature.Communities } : []);

        public Task<bool> AllowsAsync(string text, CancellationToken cancellationToken) => Task.FromResult(allows);
    }

    private sealed class Records : ICommunities, ICommunityMembers
    {
        public List<string> Calls { get; } = [];

        public CommunityPlan? Plan { get; private set; }

        public Task<Outcome<Guid>> CreateAsync(Guid userId, CommunityPlan plan, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Plan = plan;
            return DoneAsync("create", Record);
        }

        public Task<Outcome<ChangedContent>> UpdateAsync(Guid userId, Guid communityId, CommunityPlan plan,
            DateTimeOffset now, CancellationToken cancellationToken) =>
            DoneAsync("update", new ChangedContent("published", ChangeWaits: true));

        public Task<Refusal?> SubmitAsync(Guid userId, Guid communityId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("submit");

        public Task<Refusal?> CloseAsync(Guid userId, Guid communityId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("close");

        public Task<Outcome<CommunityDetails>> GetAsync(Guid userId, Guid communityId,
            CancellationToken cancellationToken) => DoneAsync("get",
                new CommunityDetails(null!, "", "", null, null, null, null, null, null));

        public Task<Outcome<Page<CommunityCard>>> BrowseAsync(Guid userId, CommunityFilter filter, PageRequest page,
            CancellationToken cancellationToken) => DoneAsync("browse", new Page<CommunityCard>([], null));

        public Task<IReadOnlyList<CommunityCard>> FindAsync(Guid userId, IReadOnlyCollection<Guid> communityIds,
            CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<CommunityCard>>([]);

        public Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<Outcome<CommunityMemberState>> JoinAsync(Guid userId, Guid communityId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("join", CommunityMemberState.Pending);

        public Task<Refusal?> LeaveAsync(Guid userId, Guid communityId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("leave");

        public Task<Refusal?> InviteAsync(Guid userId, Guid communityId, Guid otherId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("invite");

        public Task<Refusal?> AnswerAsync(Guid userId, Guid communityId, Guid otherId, bool accept, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync(accept ? "accept" : "decline");

        public Task<Refusal?> RemoveAsync(Guid userId, Guid communityId, Guid otherId, bool ban, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync(ban ? "ban" : "remove");

        public Task<Refusal?> ChangeRoleAsync(Guid userId, Guid communityId, Guid otherId, CommunityRole role,
            DateTimeOffset now, CancellationToken cancellationToken) => DoneAsync(role.ToString());

        public Task<Refusal?> TransferAsync(Guid userId, Guid communityId, Guid otherId, DateTimeOffset now,
            CancellationToken cancellationToken) => DoneAsync("transfer");

        public Task<Outcome<Page<CommunityMember>>> ListAsync(Guid userId, Guid communityId,
            CommunityMemberState state, PageRequest page, CancellationToken cancellationToken) =>
            DoneAsync(state.ToString(), new Page<CommunityMember>([], null));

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

    private static Task<Outcome<Guid>> CreateAsync(Records records, CommunityCommand command, Rules? rules = null)
    {
        rules ??= new Rules();
        return new CreateCommunityHandler(new FeatureGate(Caller, rules),
            new CommunityPlanCheck(new PublicTextCheck(rules)), records, Clock)
            .HandleAsync(command, CancellationToken.None);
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
            await CreateAsync(records, Valid with { Name = " Walkers ", Scope = "global", AreaCode = null })).Value);
        Assert.Equal("Walkers", records.Plan!.Name);
        Assert.Equal(CommunityScope.Global, records.Plan.Scope);
        Assert.Null(records.Plan.AreaCode);
    }

    [Fact]
    public async Task AWrongPlanReachesNothingAsync()
    {
        var records = new Records();
        foreach (var (field, command) in new (string, CommunityCommand)[]
                 {
                     ("name", Valid with { Name = null }), ("name", Valid with { Name = "a\nb" }),
                     ("description", Valid with { Description = "a\0b" }), ("rules", Valid with { Rules = " " }),
                     ("category", Valid with { Category = "A" }), ("scope", Valid with { Scope = "Local" }),
                     ("areaCode", Valid with { AreaCode = null }), ("areaCode", Valid with { Scope = "global" }),
                     ("areaCode", Valid with { Scope = "regional", AreaCode = "A" }),
                     ("visibility", Valid with { Visibility = "" }), ("joining", Valid with { Joining = null })
                 })
        {
            Assert.Equal(new Refusal.Invalid(field), ReasonOf(await CreateAsync(records, command)));
        }

        Assert.Equal(new Refusal.ContactDetails("rules"),
            ReasonOf(await CreateAsync(records, Valid with { Rules = "Call 9841234567" })));
        Assert.Equal(new Refusal.TextNotAllowed("name"),
            ReasonOf(await CreateAsync(records, Valid, new Rules(allows: false))));
        Assert.Empty(records.Calls);
    }

    [Fact]
    public async Task WhatTheAppSentIsCheckedAsync()
    {
        var records = new Records();
        var gate = new FeatureGate(Caller, new Rules());
        var browse = new BrowseCommunitiesHandler(gate, records);
        foreach (var wrong in new BrowseCommunitiesCommand[]
                 {
                     new([.. Enumerable.Range(0, 11).Select(index => "a" + index)], null, null, null, null, null),
                     new(null, "Pokhara", null, null, null, null), new(null, null, "planet", null, null, null),
                     new(null, null, null, null, "x", null), new(null, null, null, null, null, 0)
                 })
        {
            Assert.IsType<Refusal.Invalid>(ReasonOf(await browse.HandleAsync(wrong, default)));
        }

        var members = new ListCommunityMembersHandler(gate, records);
        Assert.IsType<Refusal.Invalid>(ReasonOf(await members.HandleAsync(Record, "removed", null, null, default)));
        Assert.IsType<Refusal.Invalid>(ReasonOf(await members.HandleAsync(Record, "accepted", null, 51, default)));
        Assert.Equal(new Refusal.Invalid("role"),
            ReasonOf(await new ChangeCommunityRoleHandler(gate, records, Clock)
                .HandleAsync(Record, Account, "owner", default)));
        Assert.Empty(records.Calls);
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
        var check = new CommunityPlanCheck(new PublicTextCheck(rules));
        var saved = new SavedItemsFake();
        object?[] results =
        [
            await new BrowseCommunitiesHandler(gate, records)
                .HandleAsync(new BrowseCommunitiesCommand(null, null, null, null, null, null), default),
            await new CreateCommunityHandler(gate, check, records, Clock).HandleAsync(Valid, default),
            await new GetCommunityHandler(gate, records, saved).HandleAsync(Record, default),
            await new UpdateCommunityHandler(gate, check, records, Clock).HandleAsync(Record, Valid, default),
            await new SubmitCommunityHandler(gate, records, Clock).HandleAsync(Record, default),
            await new CloseCommunityHandler(gate, records, Clock).HandleAsync(Record, default),
            await new JoinCommunityHandler(gate, records, Clock).HandleAsync(Record, default),
            await new LeaveCommunityHandler(gate, records, Clock).HandleAsync(Record, default),
            await new InviteToCommunityHandler(gate, records, Clock).HandleAsync(Record, Account, default),
            await new TransferCommunityHandler(gate, records, Clock).HandleAsync(Record, Account, default),
            await new ListCommunityMembersHandler(gate, records).HandleAsync(Record, "accepted", null, null, default),
            await new AcceptCommunityMemberHandler(gate, records, Clock).HandleAsync(Record, Account, default),
            await new DeclineCommunityMemberHandler(gate, records, Clock).HandleAsync(Record, Account, default),
            await new RemoveCommunityMemberHandler(gate, records, Clock).HandleAsync(Record, Account, true, default),
            await new ChangeCommunityRoleHandler(gate, records, Clock)
                .HandleAsync(Record, Account, "moderator", default)
        ];
        Assert.Equal(expected is null ? [(SavedItemType.Community, Record)] : [], saved.Asked);
        Assert.All(results, result => Assert.Equal(expected, ReasonOf(result)?.GetType().Name));
        Assert.Equal(expected is null
            ? ["browse", "create", "get", "update", "submit", "close", "join", "leave", "invite", "transfer",
                "Accepted", "accept", "decline", "ban", "Moderator"]
            : [], records.Calls);
    }
}
