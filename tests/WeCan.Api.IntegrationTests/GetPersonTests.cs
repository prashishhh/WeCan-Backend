using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.People;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.PeopleApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetPerson: the whole profile, and one answer for everybody who cannot be seen.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetPersonTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        await ChangeAsync(asha);
        using var bikash = await PersonAsync(people, ("interests", new JsonArray("music", "trekking")));
        var main = PhotosApi.Ids(await PhotosApi.ListAsync(bikash.Client)).Single();
        var second = await PhotosApi.ApprovedAsync(bikash.Id, showsFace: false);
        await PhotosApi.UploadedAsync(bikash.Client);

        using var response = await OpenAsync(asha.Client, bikash.Id);
        var text = await response.Content.ReadAsStringAsync();
        var profile = await AccountNamesApi.OkAsync(response);
        Assert.Equal(["person", "bio", "interests", "languages", "photos"], profile.Select(member => member.Key));
        Assert.Equal(bikash.Id, profile["person"]!["userId"]!.GetValue<Guid>());
        Assert.Equal(Bio, profile["bio"]!.GetValue<string>());
        Assert.Equal(["music", "trekking"], Strings(profile["interests"]));
        Assert.Equal(["english", "nepali"], Strings(profile["languages"]));

        // The photo that waits for its check is not there, and nothing private is either.
        Assert.Equal([main, second], PhotosApi.Ids(profile["photos"]!.AsArray()));
        Assert.Equal($"https://photos.wecan.test/{main:N}/large",
            profile["photos"]![0]!["links"]!["large"]!.GetValue<string>());
        Assert.Equal(profile["photos"]![0]!["links"]!["small"]!.GetValue<string>(),
            profile["person"]!["photo"]!["small"]!.GetValue<string>());
        Assert.DoesNotContain(bikash.Email, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("1990", text, StringComparison.Ordinal);
        Assert.DoesNotContain("latitude", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("score", text, StringComparison.OrdinalIgnoreCase);

        // A single photo and the profile can be reported with what this answer names.
        using var report = await SafetyApi.ReportAsync(asha.Client, second, "harassment", targetType: "photo");
        Assert.True(report.IsSuccessStatusCode);
    }

    [Fact]
    public async Task NobodyCopiesEverybodyAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        await FillsUpAsync(PeopleRules.ProfilesPerWindow, () => OpenAsync(asha.Client, Guid.NewGuid()));

        using var bikash = await people.VisibleAsync();
        await FillsUpAsync(PeopleRules.PagesPerWindow,
            () => bikash.Client.GetAsync(new Uri("/api/v1/people?limit=1", UriKind.Relative)));
    }

    // Two at once want the last place, and only one of them gets it.
    private static async Task FillsUpAsync(int limit, Func<Task<HttpResponseMessage>> sendAsync)
    {
        for (var i = 1; i < limit; i++)
        {
            using var allowed = await sendAsync();
            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }

        var last = await Task.WhenAll(sendAsync(), sendAsync());
        var refused = Assert.Single(last, answer => answer.StatusCode == HttpStatusCode.TooManyRequests);
        await AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.True(refused.Headers.RetryAfter!.Delta > TimeSpan.Zero);
        Array.ForEach(last, answer => answer.Dispose());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        await AssertClosedAsync(people.Api, client => OpenAsync(client, bikash.Id));
        async Task AssertGoneAsync(HttpClient client, Guid userId)
        {
            using var response = await OpenAsync(client, userId);
            await AssertProblemAsync(response, HttpStatusCode.NotFound, "not_found");
        }

        using var hidden = await people.HiddenAsync();
        await AssertGoneAsync(asha.Client, hidden.Id);
        using var unfinished = await OpenAsync(hidden.Client, asha.Id);
        await AssertProblemAsync(unfinished, HttpStatusCode.Conflict, "profile_incomplete");
        await AssertGoneAsync(asha.Client, Guid.NewGuid());
        await AssertGoneAsync(asha.Client, asha.Id);

        await ProfileAsync(asha.Client, bikash.Id);
        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(bikash.Client, asha.Id));
        await AssertGoneAsync(asha.Client, bikash.Id);
        await AssertGoneAsync(bikash.Client, asha.Id);

        using var chandra = await people.VisibleAsync();
        await ProfileAsync(asha.Client, chandra.Id);
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", chandra.Id);
        await AssertGoneAsync(asha.Client, chandra.Id);
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 1 WHERE id = $1", chandra.Id);

        people.Switches.On.Remove(DiscoveryFeature.People);
        await AssertGoneAsync(asha.Client, chandra.Id);
    }
}
