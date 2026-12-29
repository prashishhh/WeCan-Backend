using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetDiscoveryProfile: the caller's own answers and what is still missing.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetDiscoveryProfileTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            using var first = await DiscoveryProfileApi.ReadAsync(client);
            var empty = await OkAsync(first);
            Assert.True(first.Headers.CacheControl!.NoStore);
            Assert.Equal(["intents", "interests", "area", "bio", "photo"], Strings(empty["missing"]));
            Assert.Empty(Strings(empty["interests"]));
            Assert.Null(empty["area"]);
            Assert.Null(empty["bio"]);
            Assert.False(empty["showAge"]!.GetValue<bool>());
            Assert.False(empty["visible"]!.GetValue<bool>());
            // The version published now, not the one scheduled for tomorrow.
            Assert.Equal("1", empty["consentDocument"]!["version"]!.GetValue<string>());

            // Reading stores nothing.
            Assert.Equal(0, await api.Registration.CountAsync(
                "SELECT count(*) FROM wecan.discovery_profiles WHERE user_id = $1", userId));

            using var saved = await SaveAsync(client, Answers());
            await OkAsync(saved);
            using var second = await DiscoveryProfileApi.ReadAsync(client);
            var profile = await OkAsync(second);
            Assert.Equal(["friendship", "study"], Strings(profile["intents"]));
            Assert.Equal(["coffee-and-tea", "trekking"], Strings(profile["interests"]));
            Assert.Equal(["english", "nepali"], Strings(profile["languages"]));
            Assert.Equal(Bio, profile["bio"]!.GetValue<string>());
            Assert.True(profile["showAge"]!.GetValue<bool>());
            Assert.Equal(["photo"], Strings(profile["missing"]));
            var area = profile["area"]!.AsObject();
            Assert.Equal("Pokhara", area["name"]!.GetValue<string>());
            Assert.Equal("पोखरा", area["nameNe"]!.GetValue<string>());
            Assert.Equal("metropolitan_city", area["type"]!.GetValue<string>());
            Assert.Equal("Kaski", area["district"]!.GetValue<string>());
            // Private details and the centre of the area are never part of the answer.
            Assert.Equal(["age", "area", "bio", "consentDocument", "intents", "interests", "languages", "missing",
                "showAge", "visible"], profile.Select(member => member.Key).Order(StringComparer.Ordinal));
            Assert.Equal(["code", "district", "districtNe", "name", "nameNe", "province", "provinceNe", "type"],
                area.Select(member => member.Key).Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public async Task TheOwnAgeIsThereWhetherOrNotOthersSeeItAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            // Before the first save, on the day of the 30th birthday.
            await BornAsync("interval '30 years'");
            using var first = await DiscoveryProfileApi.ReadAsync(client);
            Assert.Equal(30, (await OkAsync(first))["age"]!.GetValue<int>());

            // The day before it, with the age hidden from others and then shown.
            await BornAsync("interval '30 years' - interval '1 day'");
            foreach (var shown in new[] { false, true })
            {
                using var saved = await SaveAsync(client, Answers(("showAge", shown)));
                var answer = await OkAsync(saved);
                Assert.Equal(shown, answer["showAge"]!.GetValue<bool>());
                Assert.Equal(29, answer["age"]!.GetValue<int>());
                using var read = await DiscoveryProfileApi.ReadAsync(client);
                Assert.Equal(29, (await OkAsync(read))["age"]!.GetValue<int>());
            }
        }

        // The service counts by the UTC date.
        Task BornAsync(string ago) => api.Registration.ExecuteAsync(
            $"UPDATE wecan.user_profiles SET date_of_birth = (now() AT TIME ZONE 'UTC')::date - ({ago}) "
            + "WHERE user_id = $1",
            userId);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, DiscoveryProfileApi.ReadAsync);

        // Each person reads only their own answers.
        var (first, _, _) = await DiscoveryProfileApi.SignedInAsync(api);
        var (second, _, firstId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (first)
        using (second)
        {
            using var saved = await SaveAsync(first, Answers());
            await OkAsync(saved);
            using var other = await GetAsync(second, $"{DiscoveryProfileApi.Route}?userId={firstId}");
            Assert.Null((await OkAsync(other))["bio"]);
        }
    }
}
