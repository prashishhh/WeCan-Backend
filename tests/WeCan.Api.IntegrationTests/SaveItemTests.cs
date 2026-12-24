using System.Net;
using WeCan.Application.Features.Discovery.SavedItems;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;
using static WeCan.Api.IntegrationTests.SavedItemsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SaveItem: only what the caller can see, once, and up to the limit even for requests sent at once.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SaveItemTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var saved = new SavedItemsApi();
        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(saved.Api);
        using (client)
        {
            var place = saved.Places.Add(new ItemCard("Phewa Lake"));
            await DoneAsync(SavedItemsApi.SaveAsync(client, "place", place));
            await DoneAsync(SavedItemsApi.SaveAsync(client, "place", place));
            Assert.Equal(1, await saved.CountAsync(userId));
        }
    }

    [Fact]
    public async Task TheLimitHoldsForRequestsSentAtOnceAsync()
    {
        await using var saved = new SavedItemsApi();
        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(saved.Api);
        using (client)
        {
            await saved.Api.Registration.ExecuteAsync("""
                INSERT INTO wecan.saved_items (id, user_id, item_type, item_id, created_at)
                SELECT gen_random_uuid(), $1, 4, gen_random_uuid(), now() FROM generate_series(1, $2)
                """, userId, SavedItemRules.MaxPerPerson - 1);
            var places = Enumerable.Range(0, 5).Select(i => saved.Places.Add(new ItemCard($"Place {i}"))).ToArray();
            var answers = await Task.WhenAll(places.Select(id => SavedItemsApi.SaveAsync(client, "place", id)));
            Assert.Equal(1, answers.Count(answer => answer.StatusCode == HttpStatusCode.NoContent));
            foreach (var refused in answers.Where(answer => answer.StatusCode != HttpStatusCode.NoContent))
            {
                await AssertProblemAsync(refused, HttpStatusCode.Conflict, "saved_list_full");
            }

            // An item that is already on a full list still answers as saved.
            var kept = places[Array.FindIndex(answers, answer => answer.StatusCode == HttpStatusCode.NoContent)];
            await DoneAsync(SavedItemsApi.SaveAsync(client, "place", kept));
            Assert.Equal(SavedItemRules.MaxPerPerson, await saved.CountAsync(userId));
            Array.ForEach(answers, answer => answer.Dispose());
        }
    }

    [Fact]
    public async Task ACompletedDeletionRemovesSavedItemsAsync()
    {
        await using var saved = new SavedItemsApi();
        var (client, email, userId) = await DiscoveryProfileApi.SignedInAsync(saved.Api);
        using (client)
        {
            await DoneAsync(SavedItemsApi.SaveAsync(client, "place", saved.Places.Add(new ItemCard("Phewa Lake"))));
            await AccountDeletionApi.ScheduleAsync(saved.Api.Registration, email);
            Assert.Equal(1, await saved.CountAsync(userId));
            saved.Api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
            Assert.True(await AccountDeletionApi.CompleteDueAsync(saved.Api.Registration) >= 1);
            Assert.Equal(0, await saved.CountAsync(userId));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var saved = new SavedItemsApi();
        var place = saved.Places.Add(new ItemCard("Phewa Lake"));
        await AssertClosedAsync(saved.Api, client => SavedItemsApi.SaveAsync(client, "place", place));

        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(saved.Api);
        using (client)
        {
            // Unknown, of another type, of a type nobody owns yet, of an unknown type: the same answer for each.
            foreach (var (type, id) in new[]
                     {
                         ("place", Guid.NewGuid()), ("event", place), ("opportunity", place), ("profile", userId),
                         ("Place", place)
                     })
            {
                using var refused = await SavedItemsApi.SaveAsync(client, type, id);
                await AssertProblemAsync(refused, HttpStatusCode.NotFound, "not_found");
            }

            saved.Switches.On.Remove(DiscoveryFeature.Places);
            using var closed = await SavedItemsApi.SaveAsync(client, "place", place);
            await AssertProblemAsync(closed, HttpStatusCode.NotFound, "not_found");
            Assert.Equal(0, await saved.CountAsync(userId));
        }
    }
}
