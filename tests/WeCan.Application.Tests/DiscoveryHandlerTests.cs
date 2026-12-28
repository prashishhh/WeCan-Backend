using WeCan.Application.Features.Discovery.ListDiscoveryFeatures;
using WeCan.Application.Features.Discovery.ListSavedItems;
using WeCan.Application.Features.Discovery.RemoveSavedItem;
using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Features.Discovery.SaveItem;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Discovery;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class DiscoveryHandlerTests
{
    private static readonly Guid Account = Guid.Parse("a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d");
    private static readonly Guid Place = Guid.Parse("b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e");
    private static readonly CurrentCaller Caller = new(new CallerIdentity.Account(Account, Guid.NewGuid()));
    private static readonly CurrentCaller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    /// <summary>One person's shelf: places are on, one place is visible, and changes are counted.</summary>
    private sealed class World(SavedItemChange change = SavedItemChange.Done, bool eligible = true)
        : IFeatureSwitches, IDiscoveryAccess, ISavableItems, ISavedItems
    {
        public HashSet<DiscoveryFeature> On { get; } = [DiscoveryFeature.Places, DiscoveryFeature.People];
        public int Changes { get; private set; }
        public IReadOnlyCollection<SavedItemType> Listed { get; private set; } = [];
        public SavedItemType Type => SavedItemType.Place;

        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(On);

        public Task<bool> IsAllowedAsync(Guid userId, CancellationToken cancellationToken) => Task.FromResult(eligible);

        public Task<IReadOnlyDictionary<Guid, ItemCard>> FindAsync(Guid viewerId, IReadOnlyCollection<Guid> itemIds,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, ItemCard>>(itemIds.Where(id => id == Place)
                .ToDictionary(id => id, _ => new ItemCard("Phewa Lake")));

        public Task<SavedItemChange> SaveAsync(Guid userId, SavedItemType type, Guid itemId, DateTimeOffset now,
            CancellationToken cancellationToken) => ChangeAsync();

        public Task<SavedItemChange> RemoveAsync(Guid userId, SavedItemType type, Guid itemId,
            CancellationToken cancellationToken) => ChangeAsync();

        public Task<bool> HasAsync(Guid userId, SavedItemType type, Guid itemId,
            CancellationToken cancellationToken) => Task.FromResult(itemId == Place);

        public Task<Page<SavedItem>?> ListAsync(Guid userId, IReadOnlyCollection<SavedItemType> types,
            PageRequest page, CancellationToken cancellationToken)
        {
            Listed = types;
            return Task.FromResult(eligible
                ? new Page<SavedItem>([
                    new SavedItem(Guid.NewGuid(), SavedItemType.Place, Place, RegistrationFakes.Now),
                    new SavedItem(Guid.NewGuid(), SavedItemType.Place, Guid.NewGuid(), RegistrationFakes.Now)
                ], null)
                : null);
        }

        private Task<SavedItemChange> ChangeAsync()
        {
            Changes++;
            return Task.FromResult(change);
        }
    }

    private static Task<SaveItemResult> SaveAsync(World world, string type, Guid id, CurrentCaller? caller = null) =>
        new SaveItemHandler(caller ?? Caller, world, [world], world, new RegistrationFakes.Clock())
            .HandleAsync(type, id, CancellationToken.None);

    private static Task<RemoveSavedItemResult> RemoveAsync(World world, string type, CurrentCaller? caller = null) =>
        new RemoveSavedItemHandler(caller ?? Caller, world).HandleAsync(type, Place, CancellationToken.None);

    private static Task<ListSavedItemsResult> ListAsync(World world, int? limit = null, CurrentCaller? caller = null,
        string? type = null) =>
        new ListSavedItemsHandler(caller ?? Caller, world, [world], world)
            .HandleAsync(type, null, limit, CancellationToken.None);

    private static Task<ListDiscoveryFeaturesResult> FeaturesAsync(World world, CurrentCaller? caller = null) =>
        new ListDiscoveryFeaturesHandler(caller ?? Caller, world, world).HandleAsync(CancellationToken.None);

    [Fact]
    public async Task OpenFeaturesComeInTheirFixedOrderAsync()
    {
        var found = Assert.IsType<ListDiscoveryFeaturesResult.Found>(await FeaturesAsync(new World()));
        Assert.Equal(["people", "places"], found.Features);
        Assert.IsType<ListDiscoveryFeaturesResult.NotEligible>(await FeaturesAsync(new World(eligible: false)));
        Assert.IsType<ListDiscoveryFeaturesResult.Forbidden>(await FeaturesAsync(new World(), Outsider));
    }

    [Fact]
    public async Task SaveOutcomesAreMappedAsync()
    {
        Assert.IsType<SaveItemResult.Saved>(await SaveAsync(new World(), "place", Place));
        Assert.IsType<SaveItemResult.Full>(await SaveAsync(new World(SavedItemChange.Full), "place", Place));
        Assert.IsType<SaveItemResult.NotEligible>(
            await SaveAsync(new World(SavedItemChange.NotEligible), "place", Place));
    }

    [Fact]
    public async Task WhatTheCallerCannotSeeIsNotSavedAsync()
    {
        var world = new World();
        Assert.IsType<SaveItemResult.NotFound>(await SaveAsync(world, "place", Guid.NewGuid()));
        Assert.IsType<SaveItemResult.NotFound>(await SaveAsync(world, "event", Place));
        Assert.IsType<SaveItemResult.NotFound>(await SaveAsync(world, "profile", Place));
        Assert.IsType<SaveItemResult.Forbidden>(await SaveAsync(world, "place", Place, Outsider));
        world.On.Clear();
        Assert.IsType<SaveItemResult.NotFound>(await SaveAsync(world, "place", Place));
        Assert.Equal(0, world.Changes);
    }

    [Fact]
    public async Task RemovalOutcomesAreMappedAsync()
    {
        var closed = new World();
        closed.On.Clear();
        Assert.IsType<RemoveSavedItemResult.Removed>(await RemoveAsync(closed, "place"));
        Assert.IsType<RemoveSavedItemResult.NotEligible>(
            await RemoveAsync(new World(SavedItemChange.NotEligible), "place"));
        var untouched = new World();
        Assert.IsType<RemoveSavedItemResult.NotFound>(await RemoveAsync(untouched, "profile"));
        Assert.IsType<RemoveSavedItemResult.Forbidden>(await RemoveAsync(untouched, "place", Outsider));
        Assert.Equal(0, untouched.Changes);
    }

    [Fact]
    public async Task AnItemThatIsGoneHasNoCardAsync()
    {
        var world = new World();
        var found = Assert.IsType<ListSavedItemsResult.Found>(await ListAsync(world));
        Assert.Equal("Phewa Lake", found.Page.Items[0].Card?.Title);
        Assert.Null(found.Page.Items[1].Card);
        Assert.Equal([SavedItemType.Place], world.Listed);
        Assert.IsType<ListSavedItemsResult.Invalid>(await ListAsync(world, 0));
        foreach (var type in new[] { "profile", "Place", "" })
        {
            Assert.IsType<ListSavedItemsResult.Invalid>(await ListAsync(world, type: type));
        }

        Assert.IsType<ListSavedItemsResult.Forbidden>(await ListAsync(world, caller: Outsider));
        Assert.IsType<ListSavedItemsResult.NotEligible>(await ListAsync(new World(eligible: false)));
    }
}
