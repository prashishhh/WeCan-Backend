using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CloseStaffAccount: access ends at once, the record stays, and the team keeps a manager.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CloseStaffAccountTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        using var member = await StaffAsync(api);
        using (var closed = await PostAsync(manager.Client, Closure(member.Id), Reason("Left the team")))
        {
            Assert.Equal(HttpStatusCode.NoContent, closed.StatusCode);
        }

        using var open = await GetAsync(member.Client, CurrentSession);
        await AssertProblemAsync(open, HttpStatusCode.Unauthorized, "unauthenticated");
        var last = (await ActionsAsync(member.Id))[^1];
        Assert.Equal((3, manager.Id, "Left the team"), ((int)last.Kind, last.By!.Value, last.Reason!));
        Assert.Equal(1, await OwnerScalarAsync<long>("""
            SELECT count(*) FROM wecan.staff_accounts
            WHERE id = $1 AND status = 3 AND password_hash IS NULL AND authenticator_secret IS NULL
            """, member.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (id, _, _) = await InvitedAsync(api, StaffRole.Staff);
        await AssertManagerOnlyAsync(api, client => PostAsync(client, Closure(id), Reason()));

        using var manager = await ManagerAsync(api);
        using (var own = await PostAsync(manager.Client, Closure(manager.Id), Reason()))
        {
            await AssertProblemAsync(own, HttpStatusCode.Conflict, "own_account");
        }

        using (var reason = await PostAsync(manager.Client, Closure(id), Reason("")))
        {
            await AssertProblemAsync(reason, HttpStatusCode.BadRequest, "invalid_input");
        }

        // Closing twice finds nothing open the second time.
        using (var closed = await PostAsync(manager.Client, Closure(id), Reason()))
        {
            Assert.Equal(HttpStatusCode.NoContent, closed.StatusCode);
        }

        using var again = await PostAsync(manager.Client, Closure(id), Reason());
        await AssertProblemAsync(again, HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task TwoManagersCannotCloseEachOtherAsync()
    {
        await using var api = new SignInApi();
        using var one = await ManagerAsync(api);
        using var two = await ManagerAsync(api);
        var results = await Task.WhenAll(PostAsync(one.Client, Closure(two.Id), Reason()),
            PostAsync(two.Client, Closure(one.Id), Reason()));
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(1, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.staff_accounts WHERE id IN ($1, $2) AND status = 2", one.Id, two.Id));
        foreach (var response in results)
        {
            response.Dispose();
        }
    }

    private static string Closure(Guid staffId) => $"{Members}/{staffId}/closure";
}
