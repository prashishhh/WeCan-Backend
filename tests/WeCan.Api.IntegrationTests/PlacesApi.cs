using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Places.RefreshPlaces;
using WeCan.Domain.Features.Discovery;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that refresh and read places, with a stand-in for the download of OpenStreetMap.</summary>
/// <remarks>
/// A refresh is about all places at once and all tests share one database, so each test starts without any.
/// </remarks>
internal sealed class PlacesApi : IAsyncDisposable
{
    public const string Places = "/api/v1/places";
    public const string StaffPlaces = "/api/v1/staff/places";

    private PlacesApi()
    {
        People = new ConnectionsApi(more: services => services
            .AddSingleton<IPlaceSource>(Source)
            .AddScoped<RefreshPlacesHandler>());
        People.Switches.On.UnionWith([DiscoveryFeature.Places, DiscoveryFeature.Activities, DiscoveryFeature.Events]);
    }

    public ConnectionsApi People { get; }

    /// <summary>What the source answers to the next refresh.</summary>
    public FakeSource Source { get; } = new();

    /// <summary>The API with Places switched on, and no place in it.</summary>
    public static async Task<PlacesApi> StartAsync()
    {
        await StaffApi.OwnerScalarAsync<bool>("""
            WITH places AS (DELETE FROM wecan.places), refreshes AS (DELETE FROM wecan.place_refreshes) SELECT true
            """);
        return new PlacesApi();
    }

    public ValueTask DisposeAsync() => People.DisposeAsync();

    /// <summary>A café in Kathmandu, with any part of it replaced through <c>with</c>.</summary>
    public static SourcePlace Cafe(int number, string name = "Himalayan Java") =>
        new($"node/{number}", name, "cafe", "Tridevi Marg, Kathmandu", 27.7045m, 85.3075m, "Mo-Su 07:00-21:00", ["wifi"]);

    /// <summary>Refreshes the places a week after the last time.</summary>
    public async Task<PlaceRefresh?> RefreshAsync(params SourcePlace[] places)
    {
        Source.Places = places;
        People.Api.Registration.Clock.Advance(TimeSpan.FromDays(7));
        return await RunAsync();
    }

    /// <summary>Runs the refresh as the background service does.</summary>
    public async Task<PlaceRefresh?> RunAsync()
    {
        await using var scope = People.Api.Registration.Host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<RefreshPlacesHandler>()
            .HandleAsync(CancellationToken.None);
    }

    /// <summary>The identifier of an entry of the source.</summary>
    public static Task<Guid> IdAsync(int number) => StaffApi.OwnerScalarAsync<Guid>(
        "SELECT place_id FROM wecan.place_source_entries WHERE external_id = $1", $"node/{number}");

    public static Task<HttpResponseMessage> BrowseAsync(HttpClient client, string query = "") =>
        client.GetAsync(new Uri(Places + query, UriKind.Relative));

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid id) =>
        client.GetAsync(new Uri($"{Places}/{id}", UriKind.Relative));

    /// <summary>A place page that opens.</summary>
    public static async Task<JsonObject> OpenedAsync(HttpClient client, Guid id)
    {
        using var response = await GetAsync(client, id);
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>The names of the places of a list, in its order.</summary>
    public static async Task<string[]> NamesAsync(HttpClient client, string query = "") =>
        [.. (await ItemsAsync(BrowseAsync(client, query))).Select(item => item!["name"]!.GetValue<string>())];

    /// <summary>What the staff dashboard sends to save the café of <see cref="Cafe"/> as it is.</summary>
    public static JsonObject Content(string name = "Himalayan Java") => new()
    {
        ["name"] = name,
        ["category"] = "cafe",
        ["address"] = "Tridevi Marg, Kathmandu",
        ["latitude"] = 27.7045m,
        ["longitude"] = 85.3075m,
        ["openingHours"] = "Mo-Su 07:00-21:00",
        ["facilities"] = new JsonArray("wifi")
    };

    /// <summary>The body of a correction.</summary>
    public static JsonObject Correction(JsonObject content, int reportCount = 0) =>
        new() { ["content"] = content, ["reportCount"] = reportCount };

    public static Task<HttpResponseMessage> CorrectAsync(HttpClient staff, Guid id, JsonObject body) =>
        staff.PutAsJsonAsync(new Uri($"{StaffPlaces}/{id}", UriKind.Relative), body);

    public static Task<HttpResponseMessage> CheckAsync(HttpClient staff, Guid id, int reportCount = 0) =>
        StaffApi.PostAsync(staff, $"{StaffPlaces}/{id}/check", new JsonObject { ["reportCount"] = reportCount });

    public static Task<HttpResponseMessage> HideAsync(HttpClient staff, Guid id, int reportCount = 0,
        string reason = ModerationApi.Why) => StaffApi.PostAsync(staff, $"{StaffPlaces}/{id}/hide",
            new JsonObject { ["reportCount"] = reportCount, ["reason"] = reason });

    public static Task<HttpResponseMessage> ListForAllAsync(HttpClient staff, Guid id) =>
        staff.PostAsync(new Uri($"{StaffPlaces}/{id}/list", UriKind.Relative), content: null);

    public static string Cover(Guid id) => $"{StaffPlaces}/{id}/cover";

    /// <summary>What the dashboard sends with a photo that the team took.</summary>
    public static Dictionary<string, string> OwnPhoto() => new(StringComparer.Ordinal)
    {
        ["origin"] = "own_photo",
        ["source"] = "Taken by the team in Thamel",
        ["nobodyRecognisable"] = "true"
    };

    /// <summary>What the dashboard sends with a photo under an open licence.</summary>
    public static Dictionary<string, string> OpenLicence() => new(OwnPhoto(), StringComparer.Ordinal)
    {
        ["origin"] = "open_licence",
        ["source"] = "https://commons.wikimedia.org/wiki/File:Cafe.jpg",
        ["creditText"] = "Asha Rai, CC BY-SA 4.0",
        ["creditUrl"] = "https://commons.wikimedia.org/wiki/File:Cafe.jpg"
    };

    public static async Task<HttpResponseMessage> SetCoverAsync(HttpClient staff, Guid id,
        Dictionary<string, string>? fields = null, byte[]? file = null)
    {
        using var part = new ByteArrayContent(file ?? PhotosApi.Picture(800, 450));
        part.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        using var form = new MultipartFormDataContent { { part, "file", "cover.jpg" } };
        foreach (var (name, value) in fields ?? OwnPhoto())
        {
            form.Add(new StringContent(value), name);
        }

        return await staff.PutAsync(new Uri(Cover(id), UriKind.Relative), form);
    }

    public static Task<HttpResponseMessage> RemoveCoverAsync(HttpClient staff, Guid id) =>
        staff.DeleteAsync(new Uri(Cover(id), UriKind.Relative));

    /// <summary>The key of the stored files of a cover, or an empty text without one.</summary>
    public static Task<string> CoverKeyAsync(Guid id) => StaffApi.OwnerScalarAsync<string>(
        "SELECT coalesce((SELECT storage_key FROM wecan.place_covers WHERE place_id = $1), '')", id);

    public static Task<HttpResponseMessage> StaffGetAsync(HttpClient staff, string route) =>
        staff.GetAsync(new Uri(StaffPlaces + route, UriKind.Relative));

    /// <summary>What the dashboard shows about a place.</summary>
    public static async Task<JsonObject> StaffOpenedAsync(HttpClient staff, Guid id)
    {
        using var response = await StaffGetAsync(staff, $"/{id}");
        return await AccountNamesApi.OkAsync(response);
    }

    /// <summary>The places that wait for staff.</summary>
    public static async Task<Guid[]> WaitingAsync(HttpClient staff)
    {
        using var response = await staff.GetAsync(new Uri(ModerationApi.Queue, UriKind.Relative));
        return [.. (await AccountNamesApi.OkAsync(response))["items"]!.AsArray()
            .Where(item => item!["type"]!.GetValue<string>() == "place")
            .Select(item => item!["itemId"]!.GetValue<Guid>())];
    }

    /// <summary>The newest recorded decision about a place, as "kind by case-was-closed reason".</summary>
    public static Task<string> LastDecisionAsync(Guid id) => StaffApi.OwnerScalarAsync<string>("""
        SELECT concat_ws(' ', kind, staff_id, case_id IS NOT NULL, reason) FROM wecan.staff_actions
        WHERE record_id = $1 ORDER BY created_at DESC, id DESC LIMIT 1
        """, id);

    /// <summary>Refreshes a week later, when staff have to sign in again.</summary>
    public async Task<PlaceRefresh?> RefreshAsync(StaffApi.Person staff, params SourcePlace[] places)
    {
        var refresh = await RefreshAsync(places);
        await StaffApi.SignInAgainAsync(People.Api, staff.Client, staff.Email, staff.Secret);
        return refresh;
    }

    /// <summary>
    /// Asserts that a call needs the scope and an account that may use Discovery, and answers 404 while Places is
    /// switched off.
    /// </summary>
    public async Task AssertGuardedAsync(Func<HttpClient, Task<HttpResponseMessage>> call)
    {
        await DiscoveryProfileApi.AssertClosedAsync(People.Api, call, ChatApi.ChatScope);
        using var asha = await People.HiddenAsync();
        People.Switches.On.Remove(DiscoveryFeature.Places);
        await RefusedAsync(call(asha.Client), HttpStatusCode.NotFound, "not_found");
        People.Switches.On.Add(DiscoveryFeature.Places);
    }

    /// <summary>A source that answers what a test wants.</summary>
    internal sealed class FakeSource : IPlaceSource
    {
        public IReadOnlyList<SourcePlace> Places { get; set; } = [];

        public Exception? Failure { get; set; }

        public Task<IReadOnlyList<SourcePlace>> ReadAsync(CancellationToken cancellationToken) =>
            Failure is { } failure ? Task.FromException<IReadOnlyList<SourcePlace>>(failure) : Task.FromResult(Places);
    }
}
