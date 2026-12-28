using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.BandApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ChangeBandPermission: two separate decisions, each on the current document and each with a record.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ChangeBandPermissionTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            // One permission never gives the other. Giving it twice records it once.
            var document = await GiveAsync(client, HealthData);
            await DoneAsync(PermitAsync(client, HealthData, given: true, document));
            Assert.False(Permission(await BandAsync(client), Collection)["given"]!.GetValue<bool>());
            Assert.Equal(1, await ConsentsAsync(api.Registration, userId, HealthData, 1));
            Assert.Equal(0, await ConsentsAsync(api.Registration, userId, Collection, 1));

            // Withdrawing either one disconnects the band at once and leaves the other as it was.
            foreach (var (withdrawn, other) in new[] { (HealthData, Collection), (Collection, HealthData) })
            {
                await ConnectedAsync(client);
                await DoneAsync(PermitAsync(client, withdrawn, given: false));
                await DoneAsync(PermitAsync(client, withdrawn, given: false));
                var band = await BandAsync(client);
                Assert.Null(band["connection"]);
                Assert.False(Permission(band, withdrawn)["given"]!.GetValue<bool>());
                Assert.True(Permission(band, other)["given"]!.GetValue<bool>());
                Assert.Equal(1, await ConsentsAsync(api.Registration, userId, withdrawn, 4));
            }
        }
    }

    [Fact]
    public async Task ASuspendedPersonCanStillWithdrawAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            await ConnectedAsync(client);
            await api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", userId);
            await DoneAsync(PermitAsync(client, HealthData, given: false));
            Assert.Equal("band_permissions", await TablesAsync(userId));
        }
    }

    [Fact]
    public async Task ANewerDocumentIsAskedForAgainAsync()
    {
        await using var api = new SignInApi();
        var (client, _, userId) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            var old = await GiveAsync(client, HealthData);
            await GiveAsync(client, Collection);
            var newer = Guid.NewGuid();
            await StaffApi.OwnerScalarAsync<Guid>("""
                INSERT INTO wecan.consent_documents (id, document_type, version, document_url, published_at, is_material)
                VALUES ($1, 'health_data', $1::text, 'https://example.invalid/newer', now(), true) RETURNING id
                """, newer);
            try
            {
                var permission = Permission(await BandAsync(client), HealthData);
                Assert.True(permission["given"]!.GetValue<bool>());
                Assert.True(permission["needsRenewal"]!.GetValue<bool>());
                using (var outdated = await PermitAsync(client, HealthData, given: true, old))
                {
                    await DiscoveryProfileApi.AssertProblemAsync(outdated, HttpStatusCode.Conflict, "consent_outdated");
                }

                using (var unasked = await ConnectAsync(client, Guid.NewGuid()))
                {
                    await DiscoveryProfileApi.AssertProblemAsync(unasked, HttpStatusCode.Conflict, "permission_required");
                }

                await DoneAsync(PermitAsync(client, HealthData, given: true, newer));
                Assert.False(Permission(await BandAsync(client), HealthData)["needsRenewal"]!.GetValue<bool>());
                await DoneAsync(ConnectAsync(client, Guid.NewGuid()));
                Assert.Equal(2, await ConsentsAsync(api.Registration, userId, HealthData, 1));
            }
            finally
            {
                // The document stays for the records that name it, but no other test meets it.
                await StaffApi.OwnerScalarAsync<Guid>("""
                    UPDATE wecan.consent_documents SET document_type = 'health_data_test' WHERE id = $1 RETURNING id
                    """, newer);
            }
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => PermitAsync(client, HealthData, given: false));
        await AssertNotEligibleAsync(api, client => PermitAsync(client, HealthData, given: true, Guid.NewGuid()));

        var (client, _, userId) = await AccountNamesApi.SignedInAsync(api, Scope);
        using (client)
        {
            var collection = Permission(await BandAsync(client), Collection)["document"]!["documentId"]!.GetValue<Guid>();
            foreach (var type in new[] { "marketing", "HEALTH_DATA", "1" })
            {
                using var unknown = await PermitAsync(client, type, given: true, collection);
                await DiscoveryProfileApi.AssertProblemAsync(unknown, HttpStatusCode.NotFound, "not_found");
            }

            // The document of the other permission is not accepted for this one.
            using (var wrong = await PermitAsync(client, HealthData, given: true, collection))
            {
                await DiscoveryProfileApi.AssertProblemAsync(wrong, HttpStatusCode.Conflict, "consent_outdated");
            }

            using (var undecided = await PermitAsync(client, HealthData, given: null, collection))
            {
                var problem = await DiscoveryProfileApi.AssertProblemAsync(undecided, HttpStatusCode.BadRequest, "invalid_input");
                Assert.Equal("given", problem["field"]!.GetValue<string>());
            }

            using (var unread = await PermitAsync(client, HealthData, given: true))
            {
                var problem = await DiscoveryProfileApi.AssertProblemAsync(unread, HttpStatusCode.BadRequest, "invalid_input");
                Assert.Equal("documentId", problem["field"]!.GetValue<string>());
            }

            Assert.Equal("", await TablesAsync(userId));
        }
    }
}
