using WeCan.Application.Features.Discovery.ListOwnItems;
using WeCan.Application.Features.Discovery.OwnItems;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class OwnItemOperationTests
{
    private static readonly Guid Account = Guid.Parse("2c3d4e5f-6a7b-4c8d-9e0f-1a2b3c4d5e6f");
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

    private sealed class OwnItems(OwnItemType type) : IOwnItems
    {
        public List<(Guid UserId, bool Past, bool NeedsAnswer, PageRequest Page)> Reads { get; } = [];

        public OwnItemType Type => type;

        public Task<Outcome<Page<OwnItem>>> ListAsync(Guid userId, bool past, bool needsAnswer, PageRequest page,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Reads.Add((userId, past, needsAnswer, page));
            return Task.FromResult<Outcome<Page<OwnItem>>>(
                new Outcome<Page<OwnItem>>.Done(new Page<OwnItem>([], Next: null)));
        }
    }

    private static Task<Outcome<Page<OwnItem>>> ListAsync(CurrentCaller caller, OwnItems[] lists,
        ListOwnItemsCommand command) =>
        new ListOwnItemsHandler(caller, new FeatureGate(caller, new Switches(DiscoveryFeature.Opportunities)), lists,
            Clock).HandleAsync(command, CancellationToken.None);

    [Theory]
    [InlineData(null, false, false)]
    [InlineData("current", false, true)]
    [InlineData("past", true, false)]
    public async Task OnlyTheWantedListIsReadAsync(string? when, bool past, bool needsAnswer)
    {
        OwnItems[] lists = [new(OwnItemType.Opportunity), new(OwnItemType.Application)];
        Assert.IsType<Outcome<Page<OwnItem>>.Done>(
            await ListAsync(Caller, lists, new ListOwnItemsCommand("application", when, needsAnswer, null, 5)));
        Assert.Empty(lists[0].Reads);
        Assert.Equal((Account, past, needsAnswer, new PageRequest(null, 5)), Assert.Single(lists[1].Reads));
    }

    [Fact]
    public async Task NothingIsReadForAnOutsiderAWrongValueOrAClosedFeatureAsync()
    {
        OwnItems[] lists = [new(OwnItemType.Activity), new(OwnItemType.Application)];
        foreach (var (caller, command, expected) in new (CurrentCaller, ListOwnItemsCommand, Refusal)[]
                 {
                     (Outsider, new("application", null, false, null, null), new Refusal.Forbidden()),
                     (Caller, new(null, null, false, null, null), new Refusal.Invalid()),
                     (Caller, new("application", "later", false, null, null), new Refusal.Invalid()),
                     (Caller, new("application", null, false, null, 51), new Refusal.Invalid()),
                     (Caller, new("activity", null, false, null, null), new Refusal.NotFound())
                 })
        {
            Assert.Equal(expected,
                Assert.IsType<Outcome<Page<OwnItem>>.Refused>(await ListAsync(caller, lists, command)).Reason);
        }

        Assert.All(lists, list => Assert.Empty(list.Reads));
    }
}
