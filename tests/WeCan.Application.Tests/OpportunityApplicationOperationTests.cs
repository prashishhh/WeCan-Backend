using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Opportunities.AcceptApplication;
using WeCan.Application.Features.Opportunities.Applications;
using WeCan.Application.Features.Opportunities.ApplyToOpportunity;
using WeCan.Application.Features.Opportunities.DeclineApplication;
using WeCan.Application.Features.Opportunities.ListOpportunityApplications;
using WeCan.Application.Features.Opportunities.WithdrawApplication;
using WeCan.Application.Features.Safety.PublicText;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Opportunities;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class OpportunityApplicationOperationTests
{
    private static readonly Guid Account = Guid.Parse("0a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d");
    private static readonly Guid Listing = Guid.Parse("1b2c3d4e-5f6a-4b7c-9d8e-0f1a2b3c4d5e");
    private static readonly Guid Application = Guid.Parse("2c3d4e5f-6a7b-4c8d-9e0f-1a2b3c4d5e6f");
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
                open ? new HashSet<DiscoveryFeature> { DiscoveryFeature.Opportunities } : []);

        public Task<bool> AllowsAsync(string text, CancellationToken cancellationToken) => Task.FromResult(allows);
    }

    private sealed class Records : IOpportunityApplications
    {
        public List<string> Calls { get; } = [];

        public Task<Outcome<OwnApplication>> ApplyAsync(Guid userId, Guid opportunityId, string introduction,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls.Add($"apply {introduction}");
            return Task.FromResult<Outcome<OwnApplication>>(new Outcome<OwnApplication>.Done(
                new OwnApplication(Application, ApplicationState.Pending, null, introduction, now)));
        }

        public Task<Outcome<Guid>> AcceptAsync(Guid userId, Guid opportunityId, Guid applicationId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add("accept");
            return Task.FromResult<Outcome<Guid>>(new Outcome<Guid>.Done(applicationId));
        }

        public Task<Refusal?> DeclineAsync(Guid userId, Guid opportunityId, Guid applicationId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add("decline");
            return Task.FromResult<Refusal?>(null);
        }

        public Task<Refusal?> WithdrawAsync(Guid userId, Guid opportunityId, Guid applicationId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add("withdraw");
            return Task.FromResult<Refusal?>(null);
        }

        public Task<Outcome<Page<OpportunityApplication>>> ListAsync(Guid userId, Guid opportunityId,
            ApplicationState state, PageRequest page, CancellationToken cancellationToken)
        {
            Calls.Add($"list {state}");
            return Task.FromResult<Outcome<Page<OpportunityApplication>>>(
                new Outcome<Page<OpportunityApplication>>.Done(new Page<OpportunityApplication>([], null)));
        }
    }

    private static ApplyToOpportunityHandler Apply(Records records, Rules rules, FeatureGate gate) =>
        new(gate, new PublicTextCheck(rules), records, Clock);

    private static Refusal? ReasonOf(object? result) => result switch
    {
        null => null,
        Refusal refusal => refusal,
        _ => result.GetType().GetProperty("Reason")?.GetValue(result) as Refusal
    };

    [Fact]
    public async Task AnIntroductionIsCleanedAndMayNameAWayToReachThePersonAsync()
    {
        var records = new Records();
        var rules = new Rules();
        var apply = Apply(records, rules, new FeatureGate(Caller, rules));
        Assert.Null(ReasonOf(await apply.HandleAsync(Listing, " Ask 9841234567 ", default)));
        Assert.Equal(["apply Ask 9841234567"], records.Calls);
        foreach (var words in new[] { null, " ", "a\0b", new string('a', OpportunityRules.IntroductionMaxLength + 1) })
        {
            Assert.Equal(new Refusal.Invalid("introduction"), ReasonOf(await apply.HandleAsync(Listing, words, default)));
        }

        var strict = new Rules(allows: false);
        Assert.Equal(new Refusal.TextNotAllowed("introduction"), ReasonOf(
            await Apply(records, strict, new FeatureGate(Caller, strict)).HandleAsync(Listing, "Hello", default)));
        Assert.Single(records.Calls);
    }

    [Fact]
    public async Task AWrongListIsRefusedAsync()
    {
        var records = new Records();
        var list = new ListOpportunityApplicationsHandler(new FeatureGate(Caller, new Rules()), records);
        Assert.Equal(new Refusal.Invalid(), ReasonOf(await list.HandleAsync(Listing, "withdrawn", null, null, default)));
        Assert.Equal(new Refusal.Invalid(), ReasonOf(await list.HandleAsync(Listing, null, null, 51, default)));
        Assert.Null(ReasonOf(await list.HandleAsync(Listing, null, null, null, default)));
        Assert.Equal(["list Pending"], records.Calls);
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
        object?[] results =
        [
            await Apply(records, rules, gate).HandleAsync(Listing, "Hello", default),
            await new ListOpportunityApplicationsHandler(gate, records).HandleAsync(Listing, null, null, null, default),
            await new AcceptApplicationHandler(gate, records, Clock).HandleAsync(Listing, Application, default),
            await new DeclineApplicationHandler(gate, records, Clock).HandleAsync(Listing, Application, default),
            await new WithdrawApplicationHandler(gate, records, Clock).HandleAsync(Listing, Application, default)
        ];
        Assert.All(results, result => Assert.Equal(expected, ReasonOf(result)?.GetType().Name));
        Assert.Equal(expected is null ? results.Length : 0, records.Calls.Count);
    }
}
