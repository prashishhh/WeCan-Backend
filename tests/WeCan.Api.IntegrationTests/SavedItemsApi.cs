using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Application.Features.Discovery.Switches;
using WeCan.Domain.Features.Discovery;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// Calls that save, list and remove items, against the real database and stand-in places and events. They take the place
/// of the real features, so these tests say what may be seen and need no records of their own.
/// </summary>
internal sealed class SavedItemsApi : IAsyncDisposable
{
    public const string Route = "/api/v1/saved";

    public SavedItemsApi()
    {
        Api = new SignInApi(services: services => services
            .AddSingleton<IFeatureSwitches>(Switches)
            .RemoveAll<ISavableItems>()
            .AddSingleton<ISavableItems>(Places)
            .AddSingleton<ISavableItems>(Events));
    }

    public SignInApi Api { get; }

    public Switchboard Switches { get; } = new(DiscoveryFeature.Places, DiscoveryFeature.Events);

    public Shelf Places { get; } = new(SavedItemType.Place);

    public Shelf Events { get; } = new(SavedItemType.Event);

    public ValueTask DisposeAsync() => Api.DisposeAsync();

    public static Task<HttpResponseMessage> SaveAsync(HttpClient client, string type, Guid id) =>
        client.PutAsync(new Uri($"{Route}/{type}/{id}", UriKind.Relative), content: null);

    public static Task<HttpResponseMessage> RemoveAsync(HttpClient client, string type, Guid id) =>
        client.DeleteAsync(new Uri($"{Route}/{type}/{id}", UriKind.Relative));

    public static Task<HttpResponseMessage> ListAsync(HttpClient client, string query = "") =>
        client.GetAsync(new Uri(Route + query, UriKind.Relative));

    /// <summary>
    /// Asserts that the page of an item says whether its reader saved it, and tells nobody else, the owner included.
    /// </summary>
    public static async Task AssertShownAsync(string type, Guid id, HttpClient reader, HttpClient other,
        Func<HttpClient, Guid, Task<JsonObject>> open)
    {
        Assert.False((await open(reader, id))["saved"]!.GetValue<bool>());
        await SafetyApi.DoneAsync(SaveAsync(reader, type, id));
        Assert.True((await open(reader, id))["saved"]!.GetValue<bool>());
        Assert.False((await open(other, id))["saved"]!.GetValue<bool>());
        await SafetyApi.DoneAsync(RemoveAsync(reader, type, id));
        Assert.False((await open(reader, id))["saved"]!.GetValue<bool>());
    }

    /// <summary>How many items an account saved.</summary>
    public Task<long> CountAsync(Guid userId) =>
        Api.Registration.CountAsync("SELECT count(*) FROM wecan.saved_items WHERE user_id = $1", userId);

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
