using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.PlacesApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>AddPlace: a place of the team, listed or as a draft, with the area of its position.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AddPlaceTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = await StartAsync();
        using var asha = await api.People.HiddenAsync();
        using var staff = await StaffAsync(api.People.Api);
        var listed = await AddedAsync(staff.Client, Content("  Teacher House "), listed: true);
        var draft = await AddedAsync(staff.Client, Content("Draft house"), listed: false);
        Assert.Equal($"20 {staff.Id} f", await LastDecisionAsync(listed));

        var place = await OpenedAsync(asha.Client, listed);
        Assert.Equal("Teacher House", place["card"]!["name"]!.GetValue<string>());
        Assert.Equal("np-kathmandu-kathmandu", place["card"]!["area"]!["code"]!.GetValue<string>());
        Assert.Equal(["Teacher House"], await NamesAsync(asha.Client));
        await RefusedAsync(GetAsync(asha.Client, draft), HttpStatusCode.NotFound, "not_found");
        var card = (await StaffOpenedAsync(staff.Client, draft))["card"]!;
        Assert.Equal(("wecan", "draft"), (card["source"]!.GetValue<string>(), card["status"]!.GetValue<string>()));

        // A refresh is about entries of the source only.
        await api.RefreshAsync(Cafe(1));
        await api.RefreshAsync(Cafe(1), Cafe(2));
        using var later = await api.People.AgainAsync(asha);
        Assert.Equal(3, (await NamesAsync(later.Client)).Length);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = await StartAsync();
        await AssertStaffOnlyAsync(api.People.Api,
            client => PostAsync(client, StaffPlaces, Body(Content(), listed: true)));
        using var staff = await StaffAsync(api.People.Api);
        await RefuseAsync("name", content => content["name"] = " ");
        await RefuseAsync("name", content => content["name"] = "Two\nlines");
        await RefuseAsync("category", content => content["category"] = "casino");
        await RefuseAsync("address", content => content["address"] = new string('a', 201));
        await RefuseAsync("position", content => content["latitude"] = 91);
        await RefuseAsync("openingHours", content => content["openingHours"] = new string('a', 256));
        await RefuseAsync("facilities", content => content["facilities"] = new JsonArray("casino"));
        // Delhi.
        await RefuseAsync("position", content => (content["latitude"], content["longitude"]) = (28.6139m, 77.2090m));
        Assert.Equal(0, await OwnerScalarAsync<long>("SELECT count(*) FROM wecan.places"));

        async Task RefuseAsync(string field, Action<JsonObject> change)
        {
            var content = Content();
            change(content);
            await ModerationApi.RefusedAsync(staff.Client, StaffPlaces, Body(content, listed: true),
                HttpStatusCode.BadRequest, "invalid_input", field);
        }
    }

    private static JsonObject Body(JsonObject content, bool listed) =>
        new() { ["content"] = content, ["listed"] = listed };

    private static async Task<Guid> AddedAsync(HttpClient staff, JsonObject content, bool listed)
    {
        using var response = await PostAsync(staff, StaffPlaces, Body(content, listed));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await RegistrationApi.ReadObjectAsync(response))["placeId"]!.GetValue<Guid>();
    }
}
