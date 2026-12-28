using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Media;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.PlacesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SetPlaceCover: people see the photo of a listed place everywhere, with the credit its licence asks for.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SetPlaceCoverTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        var id = await IdAsync(1);
        using var asha = await api.People.HiddenAsync();
        using var staff = await StaffAsync(api.People.Api);
        await DoneAsync(SavedItemsApi.SaveAsync(asha.Client, "place", id));
        Assert.All(await CoversAsync(asha.Client, id), Assert.Null);

        await DoneAsync(SetCoverAsync(staff.Client, id));
        Assert.Equal($"35 {staff.Id} f", await LastDecisionAsync(id));
        var first = await CoverKeyAsync(id);
        Assert.All(await CoversAsync(asha.Client, id), cover => AssertShows(first, cover));
        Assert.Null((await OpenedAsync(asha.Client, id))["coverCredit"]);

        // Another one replaces it at once, and its credit is for everybody. Where it comes from is for the team.
        await DoneAsync(SetCoverAsync(staff.Client, id, OpenLicence()));
        var second = await CoverKeyAsync(id);
        Assert.NotEqual(first, second);
        var place = await OpenedAsync(asha.Client, id);
        AssertShows(second, place["card"]!["cover"]);
        Assert.Equal("Asha Rai, CC BY-SA 4.0", place["coverCredit"]!["text"]!.GetValue<string>());
        Assert.Equal(OpenLicence()["creditUrl"], place["coverCredit"]!["url"]!.GetValue<string>());
        Assert.DoesNotContain("open_licence", place.ToJsonString(), StringComparison.Ordinal);
        var seen = (await StaffOpenedAsync(staff.Client, id))["cover"]!;
        Assert.Equal(("open_licence", OpenLicence()["source"], "Asha Rai, CC BY-SA 4.0"),
            (seen["origin"]!.GetValue<string>(), seen["source"]!.GetValue<string>(),
                seen["creditText"]!.GetValue<string>()));
        AssertShows(second, seen["links"]);

        // The files of the first one go too, and those of the second stay.
        await ModerationApi.CleanUpAsync(api.People.Api, "photos");
        Assert.Equal([second], api.People.Api.Photos.Files.Keys);
    }

    [Fact]
    public async Task ARefreshKeepsItAndAPlaceThatIsNotListedShowsNoneAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1), Cafe(2), Cafe(3), Cafe(4));
        var id = await IdAsync(1);
        using var asha = await api.People.HiddenAsync();
        using var staff = await StaffAsync(api.People.Api);
        await DoneAsync(SavedItemsApi.SaveAsync(asha.Client, "place", id));
        await DoneAsync(SetCoverAsync(staff.Client, id));
        var key = await CoverKeyAsync(id);

        // The source renames it, loses it and finds it again.
        await api.RefreshAsync(staff, Cafe(1, "Java Coffee"), Cafe(2), Cafe(3), Cafe(4));
        using (var later = await api.People.AgainAsync(asha))
        {
            AssertShows(key, (await OpenedAsync(later.Client, id))["card"]!["cover"]);
        }

        await api.RefreshAsync(staff, Cafe(2), Cafe(3), Cafe(4));
        using (var later = await api.People.AgainAsync(asha))
        {
            await RefusedAsync(PlacesApi.GetAsync(later.Client, id), HttpStatusCode.NotFound, "not_found");
            await AssertSavedWithoutCoverAsync(later.Client);
        }

        await api.RefreshAsync(staff, Cafe(1), Cafe(2), Cafe(3), Cafe(4));
        await DoneAsync(HideAsync(staff.Client, id));
        using (var later = await api.People.AgainAsync(asha))
        {
            await AssertSavedWithoutCoverAsync(later.Client);
            Assert.DoesNotContain(key, (await BodyAsync(later.Client, Places)).ToJsonString(), StringComparison.Ordinal);

            // The team still has it, so it is back with the place.
            Assert.NotNull((await StaffOpenedAsync(staff.Client, id))["cover"]);
            await DoneAsync(ListForAllAsync(staff.Client, id));
            AssertShows(key, (await OpenedAsync(later.Client, id))["card"]!["cover"]);
        }

        await ModerationApi.CleanUpAsync(api.People.Api, "photos");
        Assert.Equal([key], api.People.Api.Photos.Files.Keys);
    }

    [Fact]
    public async Task TwoAtOnceLeaveOneAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        var id = await IdAsync(1);
        using var staff = await StaffAsync(api.People.Api);
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => SetCoverAsync(staff.Client, id)));
        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode));
        Array.ForEach(answers, answer => answer.Dispose());
        await ModerationApi.CleanUpAsync(api.People.Api, "photos");
        Assert.Equal([await CoverKeyAsync(id)], api.People.Api.Photos.Files.Keys);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        var id = await IdAsync(1);
        await AssertStaffOnlyAsync(api.People.Api, client => SetCoverAsync(client, id));
        using var staff = await StaffAsync(api.People.Api);
        await RefusedAsync(SetCoverAsync(staff.Client, Guid.NewGuid()), HttpStatusCode.NotFound, "not_found");

        await RefuseAsync("origin", OwnPhoto(), ("origin", "google_maps"));
        await RefuseAsync("source", OwnPhoto(), ("source", " "));
        await RefuseAsync("source", OwnPhoto(), ("source", new string('a', 301)));
        await RefuseAsync("creditText", OpenLicence(), ("creditText", ""));
        await RefuseAsync("creditUrl", OpenLicence(), ("creditUrl", "http://example.com"));
        await RefuseAsync("creditUrl", OpenLicence(), ("creditUrl", "javascript:alert(1)"));
        await RefuseAsync("creditUrl", OwnPhoto(), ("creditText", "Asha Rai"));
        await RefuseAsync("nobodyRecognisable", OwnPhoto(), ("nobodyRecognisable", "false"));
        Assert.Empty(api.People.Api.Photos.Files);

        foreach (var (file, status, code) in new[]
        {
            ("<svg/>"u8.ToArray(), HttpStatusCode.BadRequest, "photo_not_readable"),
            (PhotosApi.Picture(800, 399), HttpStatusCode.BadRequest, "photo_too_small"),
            (new byte[(10 * 1024 * 1024) + 1], HttpStatusCode.RequestEntityTooLarge, "photo_too_large")
        })
        {
            await RefusedAsync(SetCoverAsync(staff.Client, id, file: file), status, code);
        }

        using (var form = new MultipartFormDataContent { { new StringContent("own_photo"), "origin" } })
        {
            await RefusedAsync(staff.Client.PutAsync(new Uri(Cover(id), UriKind.Relative), form),
                HttpStatusCode.BadRequest, "photo_not_readable");
        }

        api.People.Api.Photos.Works = false;
        await RefusedAsync(SetCoverAsync(staff.Client, id), HttpStatusCode.ServiceUnavailable, "photos_unavailable");
        api.People.Api.Photos.Works = true;
        Assert.Equal("", await CoverKeyAsync(id));

        async Task RefuseAsync(string field, Dictionary<string, string> fields, (string Name, string Value) change)
        {
            fields[change.Name] = change.Value;
            using var response = await SetCoverAsync(staff.Client, id, fields);
            await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "invalid_input");
            Assert.Equal(field, (await RegistrationApi.ReadObjectAsync(response))["field"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task TheTeamHasALimitOfItsOwnAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1));
        var id = await IdAsync(1);
        using var staff = await StaffAsync(api.People.Api);
        for (var i = 0; i <= PhotoRules.UploadsPerWindow; i++)
        {
            await RefusedAsync(SetCoverAsync(staff.Client, id, file: [1, 2, 3]), HttpStatusCode.BadRequest,
                "photo_not_readable");
        }
    }

    // The home list, the places, the search, the saved items and the page of the place.
    private static async Task<JsonNode?[]> CoversAsync(HttpClient client, Guid id)
    {
        var home = await BodyAsync(client, DiscoveryApi.Home);
        var places = await BodyAsync(client, Places);
        var search = await BodyAsync(client, "/api/v1/discovery/search?q=Himalayan");
        var saved = await BodyAsync(client, SavedItemsApi.Route);
        return
        [
            Assert.Single(home["places"]!.AsArray())!["cover"],
            Assert.Single(places["items"]!.AsArray())!["cover"],
            Assert.Single(search["places"]!.AsArray())!["cover"],
            Assert.Single(saved["items"]!.AsArray())!["cover"],
            (await OpenedAsync(client, id))["card"]!["cover"]
        ];
    }

    private static async Task AssertSavedWithoutCoverAsync(HttpClient client)
    {
        var item = Assert.Single((await BodyAsync(client, SavedItemsApi.Route))["items"]!.AsArray())!;
        Assert.False(item["available"]!.GetValue<bool>());
        Assert.Null(item["cover"]);
    }

    private static void AssertShows(string key, JsonNode? cover)
    {
        Assert.NotNull(cover);
        Assert.Contains(key, cover["small"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(key, cover["large"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.NotNull(cover["expiresAt"]);
    }

    private static async Task<JsonObject> BodyAsync(HttpClient client, string route)
    {
        using var response = await client.GetAsync(new Uri(route, UriKind.Relative));
        return await AccountNamesApi.OkAsync(response);
    }
}
