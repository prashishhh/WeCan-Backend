using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>UnblockUser: the caller's own block goes, the other person's stays, and the answer never tells.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class UnblockUserTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (asha, _, ashaId) = await SignedInAsync(api);
        var (bikash, _, bikashId) = await SignedInAsync(api);
        using (asha)
        using (bikash)
        {
            await DoneAsync(BlockAsync(asha, bikashId));
            await DoneAsync(BlockAsync(bikash, ashaId));

            await DoneAsync(UnblockAsync(asha, bikashId));
            await DoneAsync(UnblockAsync(asha, bikashId));
            Assert.False(await IsBlockedAsync(api.Registration, ashaId, bikashId));

            // The other person's block still stands, and the answer above gave no hint of it.
            Assert.True(await IsBlockedAsync(api.Registration, bikashId, ashaId));
            Assert.False(await RuleAsync("may_interact", ashaId, bikashId));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertClosedAsync(api, client => UnblockAsync(client, Guid.NewGuid()));

        var (client, _, _) = await SignedInAsync(api);
        using (client)
        {
            // An account that does not exist gives the same answer as one that was never blocked.
            await DoneAsync(UnblockAsync(client, Guid.NewGuid()));
            using var malformed = await client.DeleteAsync(new Uri(Blocks + "/not-an-id", UriKind.Relative));
            Assert.Equal(HttpStatusCode.NotFound, malformed.StatusCode);
        }
    }
}
