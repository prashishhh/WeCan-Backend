using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListStaff: the whole team, for managers.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListStaffTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        using var member = await StaffAsync(api);
        var (closedId, _, _) = await InvitedAsync(api, StaffRole.Staff);
        using (var closed = await PostAsync(manager.Client, $"{Members}/{closedId}/closure", Reason("Never joined")))
        {
            Assert.Equal(HttpStatusCode.NoContent, closed.StatusCode);
        }

        using var response = await GetAsync(manager.Client, Members);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = (await RegistrationApi.ReadObjectAsync(response))["items"]!.AsArray().Select(item => item!).ToList();
        Assert.Equal("active", Find(manager.Id)["status"]!.GetValue<string>());
        Assert.Equal(member.Email, Find(member.Id)["email"]!.GetValue<string>());
        Assert.NotNull(Find(closedId)["closedAt"]);

        // Closed accounts come after every open one, whatever other tests added.
        var states = items.Select(item => item["status"]!.GetValue<string>() == "closed").ToList();
        Assert.Equal(states.Order(), states);

        JsonNode Find(Guid id) => items.Single(item => item["staffId"]!.GetValue<Guid>() == id);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertManagerOnlyAsync(api, client => GetAsync(client, Members), sensitive: false);
    }
}
