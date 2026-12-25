using System.Net;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>
/// ChangeDiscoveryVisibility: appearing only with a complete profile and a recorded consent, hiding at once, and an
/// account that stops being active never staying visible.
/// </summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ChangeDiscoveryVisibilityTests
{
    private const string DiscoveryScopes = DiscoveryProfileApi.Scope + " account:deactivate account:delete";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            var document = await AppearAsync(client);
            Assert.True(await IsVisibleAsync(api.Registration, userId));
            Assert.Equal(1, await ConsentsAsync(api.Registration, userId, action: 1));

            // Repeating the same choice records nothing.
            using var again = await VisibilityAsync(client, visible: true, document);
            await OkAsync(again);
            Assert.Equal(1, await ConsentsAsync(api.Registration, userId, action: 1));

            // Hiding needs no document, takes effect at once, keeps the answers and records the withdrawal once.
            foreach (var _ in new[] { 1, 2 })
            {
                using var hidden = await VisibilityAsync(client, visible: false);
                Assert.False((await OkAsync(hidden))["visible"]!.GetValue<bool>());
            }

            Assert.False(await IsVisibleAsync(api.Registration, userId));
            Assert.Equal(1, await ConsentsAsync(api.Registration, userId, action: 4));
            using var read = await DiscoveryProfileApi.ReadAsync(client);
            Assert.Equal(Bio, (await OkAsync(read))["bio"]!.GetValue<string>());

            // Appearing again is a new consent.
            using var back = await VisibilityAsync(client, visible: true, document);
            await OkAsync(back);
            Assert.Equal(2, await ConsentsAsync(api.Registration, userId, action: 1));
        }
    }

    [Theory]
    [InlineData("/api/v1/account/deactivation", 3)]
    [InlineData("/api/v1/account/deletion", 4)]
    public async Task AnAccountThatStopsBeingActiveIsHiddenAndStaysHiddenAsync(string route, short status)
    {
        await using var api = new SignInApi();
        var (client, email, userId) = await DiscoveryProfileApi.SignedInAsync(api, DiscoveryScopes);
        using (client)
        {
            await AppearAsync(client);
            using var ended = await client.PostAsync(new Uri(route, UriKind.Relative), content: null);
            Assert.True(ended.IsSuccessStatusCode);
        }

        Assert.Equal(status, await AccountDeletionApi.StatusAsync(api.Registration, userId));
        Assert.False(await IsVisibleAsync(api.Registration, userId));

        // The account comes back with its answers, hidden until the person turns visibility on again.
        await api.Registration.ExecuteAsync("""
            UPDATE wecan.users SET status = 1, deactivated_at = NULL, deletion_requested_at = NULL,
                                   deletion_due_at = NULL WHERE id = $1
            """, userId);
        using var returned = await ClientAsync(api, email, DiscoveryProfileApi.Scope);
        using var read = await DiscoveryProfileApi.ReadAsync(returned);
        var profile = await OkAsync(read);
        Assert.False(profile["visible"]!.GetValue<bool>());
        Assert.Equal(Bio, profile["bio"]!.GetValue<string>());
    }

    [Fact]
    public async Task ACompletedDeletionRemovesTheProfileAsync()
    {
        await using var api = new SignInApi();
        var (client, email, userId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            await AppearAsync(client);
        }

        await AccountDeletionApi.ScheduleAsync(api.Registration, email);
        api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
        Assert.True(await AccountDeletionApi.CompleteDueAsync(api.Registration) >= 1);

        foreach (var table in new[] { "discovery_profiles", "user_intents", "user_interests", "user_languages" })
        {
            Assert.Equal(0, await api.Registration.CountAsync(
                $"SELECT count(*) FROM wecan.{table} WHERE user_id = $1", userId));
        }

        // The consent history stays, attached to an identifier that leads to no person.
        Assert.Equal(1, await ConsentsAsync(api.Registration, userId, action: 1));
    }

    [Fact]
    public async Task ADeactivationAndAnAppearanceAtOnceNeverLeaveAVisibleProfileAsync()
    {
        await using var api = new SignInApi();
        for (var round = 0; round < 5; round++)
        {
            var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(api, DiscoveryScopes);
            using (client)
            {
                var document = await AppearAsync(client);
                using var hidden = await VisibilityAsync(client, visible: false);
                await OkAsync(hidden);

                var answers = await Task.WhenAll(VisibilityAsync(client, visible: true, document),
                    client.PostAsync(new Uri("/api/v1/account/deactivation", UriKind.Relative), content: null));
                Assert.True(answers[1].IsSuccessStatusCode);
                Array.ForEach(answers, answer => answer.Dispose());
                Assert.False(await IsVisibleAsync(api.Registration, userId));
            }
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => VisibilityAsync(client, visible: false));

        var (client, _, userId) = await DiscoveryProfileApi.SignedInAsync(api);
        using (client)
        {
            using var none = await VisibilityAsync(client, visible: true, Guid.NewGuid());
            var empty = await AssertProblemAsync(none, HttpStatusCode.Conflict, "profile_incomplete");
            Assert.Equal(["intents", "interests", "area", "bio", "photo"], Strings(empty["missing"]));

            // Nobody can appear before staff can approve photos, however complete the answers are.
            using var saved = await SaveAsync(client, Answers());
            var document = (await OkAsync(saved))["consentDocument"]!["documentId"]!.GetValue<Guid>();
            using var noPhoto = await VisibilityAsync(client, visible: true, document);
            var problem = await AssertProblemAsync(noPhoto, HttpStatusCode.Conflict, "profile_incomplete");
            Assert.Equal(["photo"], Strings(problem["missing"]));

            using var noDocument = await VisibilityAsync(client, visible: true);
            await AssertProblemAsync(noDocument, HttpStatusCode.BadRequest, "invalid_input");
            Assert.False(await IsVisibleAsync(api.Registration, userId));
            Assert.Equal(0, await ConsentsAsync(api.Registration, userId, action: 1));
        }

        await using var approved = new SignInApi();
        var (ready, _, readyId) = await DiscoveryProfileApi.SignedInAsync(approved);
        using (ready)
        {
            await PhotosApi.ApprovedAsync(readyId);
            using var saved = await SaveAsync(ready, Answers());
            await OkAsync(saved);

            // Another document, such as the terms, or a version not in force yet is not a consent to appear.
            foreach (var other in new[] { "document_type = 'terms'", "document_type = 'discovery' AND version = 'scheduled'" })
            {
                var id = await approved.Registration.ScalarAsync<Guid>(
                    $"SELECT id FROM wecan.consent_documents WHERE {other} LIMIT 1");
                using var outdated = await VisibilityAsync(ready, visible: true, id);
                await AssertProblemAsync(outdated, HttpStatusCode.Conflict, "consent_outdated");
            }

            Assert.False(await IsVisibleAsync(approved.Registration, readyId));
            Assert.Equal(0, await ConsentsAsync(approved.Registration, readyId, action: 1));
        }
    }
}
