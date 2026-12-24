using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Domain.Features.Discovery;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Calls that save, list and remove items, against the real database and stand-in places and events, because the
/// features that own them arrive in later steps.
/// </summary>
internal sealed class SavedItemsApi : IAsyncDisposable
{
    public const string Route = "/api/v1/saved";

    public SavedItemsApi()
    {
        Api = new SignInApi(services: services => services
            .AddSingleton<IFeatureSwitches>(Switches)
            .AddSingleton<ISavableItems>(Places)
            .AddSingleton<ISavableItems>(Events));
    }

    public SignInApi Api { get; }

    public Switchboard Switches { get; } = new();

    public Shelf Places { get; } = new(SavedItemType.Place);

    public Shelf Events { get; } = new(SavedItemType.Event);

    public ValueTask DisposeAsync() => Api.DisposeAsync();

    public static Task<HttpResponseMessage> SaveAsync(HttpClient client, string type, Guid id) =>
        client.PutAsync(new Uri($"{Route}/{type}/{id}", UriKind.Relative), content: null);

    public static Task<HttpResponseMessage> RemoveAsync(HttpClient client, string type, Guid id) =>
        client.DeleteAsync(new Uri($"{Route}/{type}/{id}", UriKind.Relative));

    public static Task<HttpResponseMessage> ListAsync(HttpClient client, string query = "") =>
        client.GetAsync(new Uri(Route + query, UriKind.Relative));

    /// <summary>How many items an account saved.</summary>
    public Task<long> CountAsync(Guid userId) =>
        Api.Registration.CountAsync("SELECT count(*) FROM wecan.saved_items WHERE user_id = $1", userId);

    /// <summary>Switches a test turns on and off. Places and events start on.</summary>
    internal sealed class Switchboard : IFeatureSwitches
    {
        public HashSet<DiscoveryFeature> On { get; } = [DiscoveryFeature.Places, DiscoveryFeature.Events];

        public Task<IReadOnlySet<DiscoveryFeature>> OnAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<DiscoveryFeature>>(On);
    }

    /// <summary>The visible items of one type.</summary>
    internal sealed class Shelf(SavedItemType type) : ISavableItems
    {
        public Dictionary<Guid, ItemCard> Visible { get; } = [];

        public SavedItemType Type => type;

        public Guid Add(ItemCard card)
        {
            var id = Guid.NewGuid();
            Visible.Add(id, card);
            return id;
        }

        public Task<IReadOnlyDictionary<Guid, ItemCard>> FindAsync(Guid viewerId, IReadOnlyCollection<Guid> itemIds,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyDictionary<Guid, ItemCard>>(
                Visible.Where(item => itemIds.Contains(item.Key)).ToDictionary());
    }
}
