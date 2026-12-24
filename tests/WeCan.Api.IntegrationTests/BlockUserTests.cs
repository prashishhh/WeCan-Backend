using System.Net;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>BlockUser: a block at once and in both directions, and the shared rules that every feature asks.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class BlockUserTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = WithApprovedPhotos();
        var (asha, _, ashaId) = await SignedInAsync(api);
        var (bikash, _, bikashId) = await SignedInAsync(api);
        using (asha)
        using (bikash)
        {
            await AppearAsync(asha);
            Assert.True(await RuleAsync("can_discover", bikashId, ashaId));

            // Repeating a block changes nothing, and the other person may block back without learning anything.
            await DoneAsync(BlockAsync(bikash, ashaId));
            await DoneAsync(BlockAsync(bikash, ashaId));
            await DoneAsync(BlockAsync(asha, bikashId));
            Assert.True(await IsBlockedAsync(api.Registration, bikashId, ashaId));
            Assert.True(await IsBlockedAsync(api.Registration, ashaId, bikashId));
        }
    }

    [Fact]
    public async Task ABlockWorksInBothDirectionsAsync()
    {
        await using var api = WithApprovedPhotos();
        var (asha, _, ashaId) = await SignedInAsync(api);
        var (bikash, _, bikashId) = await SignedInAsync(api);
        using (asha)
        using (bikash)
        {
            await AppearAsync(asha);
            await AppearAsync(bikash);
            await DoneAsync(BlockAsync(asha, bikashId));
            foreach (var rule in new[] { "can_discover", "may_interact" })
            {
                Assert.False(await RuleAsync(rule, ashaId, bikashId));
                Assert.False(await RuleAsync(rule, bikashId, ashaId));
            }

            await DoneAsync(UnblockAsync(asha, bikashId));
            Assert.True(await RuleAsync("can_discover", bikashId, ashaId));
        }
    }

    [Fact]
    public async Task OnlyEligiblePeopleWhoAppearCanBeDiscoveredAsync()
    {
        await using var api = WithApprovedPhotos();
        var (asha, _, ashaId) = await SignedInAsync(api);
        var (bikash, _, bikashId) = await SignedInAsync(api);
        using (asha)
        using (bikash)
        {
            // A hidden person can take part in shared plans but is not found. A hidden viewer may look around.
            Assert.True(await RuleAsync("may_interact", bikashId, ashaId));
            Assert.False(await RuleAsync("can_discover", bikashId, ashaId));
            await AppearAsync(asha);
            Assert.True(await RuleAsync("can_discover", bikashId, ashaId));

            // Nobody discovers themselves or an account that does not exist.
            Assert.False(await RuleAsync("can_discover", ashaId, ashaId));
            Assert.False(await RuleAsync("may_interact", ashaId, Guid.NewGuid()));

            foreach (var change in new[]
            {
                "UPDATE wecan.users SET status = 2 WHERE id = $1",
                "UPDATE wecan.users SET status = 3, deactivated_at = now() WHERE id = $1",
                """
                UPDATE wecan.users SET status = 4, deactivated_at = NULL, deletion_requested_at = now(),
                                       deletion_due_at = now() + interval '30 days' WHERE id = $1
                """
            })
            {
                await api.Registration.ExecuteAsync(change, ashaId);
                Assert.False(await RuleAsync("can_discover", bikashId, ashaId));
                Assert.False(await RuleAsync("may_interact", bikashId, ashaId));
                Assert.False(await RuleAsync("may_interact", ashaId, bikashId));
            }

            await api.Registration.ExecuteAsync("""
                UPDATE wecan.users SET status = 1, deletion_requested_at = NULL, deletion_due_at = NULL WHERE id = $1
                """, ashaId);
            await api.Registration.ExecuteAsync(
                "UPDATE wecan.user_profiles SET date_of_birth = NULL WHERE user_id = $1", ashaId);
            Assert.False(await RuleAsync("can_discover", bikashId, ashaId));
        }
    }

    [Fact]
    public async Task ACompletedDeletionRemovesBlocksInBothDirectionsAsync()
    {
        await using var api = new SignInApi();
        var (asha, email, ashaId) = await SignedInAsync(api);
        var (bikash, _, bikashId) = await SignedInAsync(api);
        using (asha)
        using (bikash)
        {
            await DoneAsync(BlockAsync(asha, bikashId));
            await DoneAsync(BlockAsync(bikash, ashaId));

            await AccountDeletionApi.ScheduleAsync(api.Registration, email);
            // During the 30 days the person may come back, so the block stays.
            Assert.True(await IsBlockedAsync(api.Registration, bikashId, ashaId));

            api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
            Assert.True(await AccountDeletionApi.CompleteDueAsync(api.Registration) >= 1);
            Assert.False(await IsBlockedAsync(api.Registration, ashaId, bikashId));
            Assert.False(await IsBlockedAsync(api.Registration, bikashId, ashaId));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => BlockAsync(client, Guid.NewGuid()));

        var (client, ownEmail, userId) = await SignedInAsync(api);
        using (client)
        {
            using var oneself = await BlockAsync(client, userId);
            await AssertProblemAsync(oneself, HttpStatusCode.BadRequest, "invalid_input");
            using var unknown = await BlockAsync(client, Guid.NewGuid());
            await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "not_found");

            var (gone, email, goneId) = await SignedInAsync(api);
            gone.Dispose();
            await AccountDeletionApi.ScheduleAsync(api.Registration, email);
            api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
            await AccountDeletionApi.CompleteDueAsync(api.Registration);
            Assert.False(await RuleAsync("may_interact", userId, goneId));

            // A deleted account answers like one that never existed. The sign-in is new, because the old token expired.
            using var later = await AccountNamesApi.ClientAsync(api, ownEmail, Scope);
            using var deleted = await BlockAsync(later, goneId);
            await AssertProblemAsync(deleted, HttpStatusCode.NotFound, "not_found");
            using var reported = await ReportAsync(later, goneId);
            await AssertProblemAsync(reported, HttpStatusCode.NotFound, "not_found");
            Assert.Equal(0, await api.Registration.CountAsync(
                "SELECT count(*) FROM wecan.blocks WHERE blocker_id = $1", userId));
        }
    }
}
