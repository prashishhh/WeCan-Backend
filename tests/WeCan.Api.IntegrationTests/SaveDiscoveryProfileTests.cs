using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SaveDiscoveryProfile: the caller's own answers, finished or not, replaced as a whole.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SaveDiscoveryProfileTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            // Half-finished answers are kept, and the profile stays hidden.
            using var half = await SaveAsync(client, Answers(("interests", new JsonArray()), ("areaCode", null),
                ("bio", null), ("languages", new JsonArray())));
            var draft = await OkAsync(half);
            Assert.Equal(["interests", "area", "bio", "photo"], Strings(draft["missing"]));
            Assert.Equal(["friendship", "study"], Strings(draft["intents"]));

            using var full = await SaveAsync(client, Answers());
            Assert.Equal(["photo"], Strings((await OkAsync(full))["missing"]));
            Assert.False(await IsVisibleAsync(api.Registration, userId));

            // A later save replaces every answer.
            using var changed = await SaveAsync(client, Answers(("intents", new JsonArray("fitness")),
                ("interests", new JsonArray("yoga")), ("areaCode", "np-kathmandu-kathmandu"),
                ("languages", new JsonArray()), ("showAge", false)));
            var profile = await OkAsync(changed);
            Assert.Equal(["fitness"], Strings(profile["intents"]));
            Assert.Equal(["yoga"], Strings(profile["interests"]));
            Assert.Empty(Strings(profile["languages"]));
            Assert.Equal("Kathmandu", profile["area"]!["name"]!.GetValue<string>());
            Assert.Equal(1, await api.Registration.CountAsync(
                "SELECT count(*) FROM wecan.user_interests WHERE user_id = $1", userId));
        }
    }

    [Fact]
    public async Task SavesAtTheSameMomentNeverMixAsync()
    {
        await using var api = new SignInApi();
        var (client, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            var one = Answers(("intents", new JsonArray("study")), ("interests", new JsonArray("chess", "science")));
            var two = Answers(("intents", new JsonArray("fitness")), ("interests", new JsonArray("gym", "yoga")));
            var responses = await Task.WhenAll(Enumerable.Range(0, 8)
                .Select(i => SaveAsync(client, (i % 2 == 0 ? one : two).DeepClone().AsObject())));
            foreach (var response in responses)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                response.Dispose();
            }

            using var read = await DiscoveryProfileApi.ReadAsync(client);
            var profile = await OkAsync(read);
            var expected = Strings(profile["intents"]) is ["study"] ? one : two;
            Assert.Equal(Strings(expected["interests"]), Strings(profile["interests"]));
        }
    }

    [Fact]
    public async Task AVisibleProfileMustStayCompleteAsync()
    {
        await using var api = WithApprovedPhotos();
        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            await AppearAsync(client);

            using var emptied = await SaveAsync(client, Answers(("bio", null), ("interests", new JsonArray())));
            var problem = await AssertProblemAsync(emptied, HttpStatusCode.Conflict, "profile_incomplete");
            Assert.Equal(["interests", "bio"], Strings(problem["missing"]));

            using var edited = await SaveAsync(client, Answers(("areaCode", "np-kathmandu-kathmandu")));
            Assert.True((await OkAsync(edited))["visible"]!.GetValue<bool>());
            Assert.Equal(2, await api.Registration.CountAsync(
                "SELECT count(*) FROM wecan.user_interests WHERE user_id = $1", userId));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => SaveAsync(client, Answers()));

        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            foreach (var (name, value, code) in new (string, JsonNode?, string)[]
                     {
                         ("intents", new JsonArray("dating"), "invalid_intents"),
                         ("intents", new JsonArray("study", "study"), "invalid_intents"),
                         ("intents", null, "invalid_input"),
                         ("interests", new JsonArray("unknown-interest"), "invalid_interests"),
                         ("interests", new JsonArray([.. Enumerable.Range(0, 11).Select(i => (JsonNode)$"i{i}")]),
                             "invalid_interests"),
                         ("interests", new JsonArray("a\0b"), "invalid_interests"),
                         ("areaCode", "np-atlantis", "invalid_area"),
                         // A district is not a place to choose, only a city or municipality is.
                         ("areaCode", "np-kaski-district", "invalid_area"),
                         ("bio", "Too short", "invalid_bio"),
                         ("bio", Bio + " \0", "invalid_bio"),
                         ("bio", Bio + " Call ९८४१२३४५६७.", "contact_details_not_allowed"),
                         ("bio", Bio + " asha@example.com", "contact_details_not_allowed"),
                         ("languages", new JsonArray("klingon"), "invalid_languages"),
                         ("showAge", "yes", "invalid_input"),
                         ("userId", userId.ToString(), "invalid_input"),
                         ("visible", true, "invalid_input")
                     })
            {
                using var refused = await SaveAsync(client, Answers((name, value)));
                await AssertProblemAsync(refused, HttpStatusCode.BadRequest, code);
            }

            // A missing member would silently erase an answer, so it is refused.
            var partial = Answers();
            partial.Remove("bio");
            using var incomplete = await SaveAsync(client, partial);
            await AssertProblemAsync(incomplete, HttpStatusCode.BadRequest, "invalid_input");

            // Nothing was stored by any refused request.
            Assert.Equal(0, await api.Registration.CountAsync(
                "SELECT count(*) FROM wecan.discovery_profiles WHERE user_id = $1", userId));
        }
    }

    [Theory]
    [InlineData("I enjoy trekking and good coffee, bitch.")]
    [InlineData("I enjoy trekking and good coffee, B I T C H.")]
    [InlineData("मलाई पदयात्रा र चिया मन पर्छ, मुजि।")]
    public async Task ABannedWordIsRefusedAndNothingIsSavedAsync(string bio)
    {
        await using var api = new SignInApi();
        var (client, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            using var saved = await SaveAsync(client, Answers());
            await OkAsync(saved);
            using var refused = await SaveAsync(client, Answers(("bio", bio), ("showAge", false)));
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "text_not_allowed");
            using var read = await DiscoveryProfileApi.ReadAsync(client);
            var profile = await OkAsync(read);
            Assert.Equal(Bio, profile["bio"]!.GetValue<string>());
            Assert.True(profile["showAge"]!.GetValue<bool>());
        }
    }

    [Fact]
    public async Task AnswersAndSearchTextAreNeverLoggedAsync()
    {
        using var logs = new GlobalExceptionHandlerTests.CapturedLogs();
        await using var api = new SignInApi(services: services => services.AddSingleton<ILoggerProvider>(logs));
        var (client, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            using var saved = await SaveAsync(client, Answers());
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            using var found = await GetAsync(client, "/api/v1/discovery/areas?query=kaski");
            Assert.Equal(HttpStatusCode.OK, found.StatusCode);
            using var refused = await SaveAsync(client, Answers(("bio", Bio + " Call 9841234567.")));
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "contact_details_not_allowed");
        }

        // The request log names the route but not the query string, which would hold the searched text.
        Assert.Contains(logs.Entries, entry => entry.Text.Contains("/discovery/areas", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Entries, entry => entry.Text.Contains(Bio, StringComparison.Ordinal)
            || entry.Text.Contains("kaski", StringComparison.OrdinalIgnoreCase)
            || entry.Text.Contains("trekking", StringComparison.Ordinal));
    }
}
