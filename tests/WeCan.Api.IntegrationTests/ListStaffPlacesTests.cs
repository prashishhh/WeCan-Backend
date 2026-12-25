using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.PlacesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListStaffPlaces: every place by name, also those that people do not see.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListStaffPlacesTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = await StartAsync();
        await api.RefreshAsync(Cafe(1, "Attic"), Cafe(2, "100% Beans"), Cafe(3, "Corner"), Cafe(4, "Attic"),
            Cafe(5, "Lakeside") with { Latitude = 28.2096m, Longitude = 83.9560m });
        using var staff = await StaffAsync(api.People.Api);
        await DoneAsync(HideAsync(staff.Client, await IdAsync(3)));

        Assert.Equal(["100% Beans", "Attic", "Attic", "Corner", "Lakeside"], await FoundAsync(""));
        Assert.Equal(["Attic", "Attic"], await FoundAsync("?name=TTI"));
        // The text is searched as it is, without wildcards.
        Assert.Equal(["100% Beans"], await FoundAsync("?name=%25"));
        Assert.Equal(["Corner"], await FoundAsync("?status=hidden"));
        Assert.Equal(["Lakeside"], await FoundAsync("?area=np-kaski-pokhara"));

        // Two places with one name do not get lost between pages.
        var pages = new List<string>();
        for (var cursor = ""; cursor is not null;)
        {
            using var response = await StaffGetAsync(staff.Client, $"?limit=2{cursor}");
            var page = await AccountNamesApi.OkAsync(response);
            pages.AddRange(page["items"]!.AsArray().Select(item => item!["placeId"]!.GetValue<string>()));
            cursor = page["nextCursor"]?.GetValue<string>() is { } next ? $"&cursor={next}" : null;
        }

        Assert.Equal(5, pages.Distinct().Count());
        Assert.Equal(5, pages.Count);

        async Task<string[]> FoundAsync(string query)
        {
            using var response = await StaffGetAsync(staff.Client, query);
            return [.. (await AccountNamesApi.OkAsync(response))["items"]!.AsArray()
                .Select(item => item!["name"]!.GetValue<string>())];
        }
    }

    [Theory]
    [InlineData("?status=gone")]
    [InlineData("?area=NOT%20A%20CODE")]
    [InlineData("?cursor=x")]
    [InlineData("?limit=51")]
    public async Task AWrongFilterIsRefusedAsync(string query)
    {
        await using var api = await StartAsync();
        using var staff = await StaffAsync(api.People.Api);
        await ConnectionsApi.RefusedAsync(StaffGetAsync(staff.Client, query), HttpStatusCode.BadRequest,
            "invalid_input");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = await StartAsync();
        await AssertStaffOnlyAsync(api.People.Api, client => StaffGetAsync(client, ""));
    }
}
