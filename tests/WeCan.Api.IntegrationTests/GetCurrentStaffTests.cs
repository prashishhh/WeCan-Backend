using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetCurrentStaff: the signed-in person, and every way a staff session ends.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetCurrentStaffTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        using var response = await GetAsync(manager.Client, CurrentSession);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl!.NoStore);
        var current = await RegistrationApi.ReadObjectAsync(response);
        Assert.Equal(api.Registration.Clock.GetUtcNow() + StaffRules.ConfirmedFor,
            current["confirmedUntil"]!.GetValue<DateTimeOffset>());
        var member = current["member"]!.AsObject();
        Assert.Equal(["appAccount", "closedAt", "createdAt", "email", "name", "role", "staffId", "status", "username"],
            member.Select(field => field.Key).Order());
        Assert.Equal(manager.Id, member["staffId"]!.GetValue<Guid>());
        Assert.Equal("manager", member["role"]!.GetValue<string>());
        Assert.Equal("active", member["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertStaffOnlyAsync(api, client => GetAsync(client, CurrentSession));
    }

    [Fact]
    public async Task ASessionEndsAfterHalfAnHourWithoutUseAsync()
    {
        await using var api = new SignInApi();
        using var member = await StaffAsync(api);
        for (var request = 0; request < 3; request++)
        {
            api.Registration.Clock.Advance(TimeSpan.FromMinutes(29));
            using var used = await GetAsync(member.Client, CurrentSession);
            Assert.Equal(HttpStatusCode.OK, used.StatusCode);
        }

        api.Registration.Clock.Advance(StaffRules.IdleLifetime);
        using var idle = await GetAsync(member.Client, CurrentSession);
        await AssertProblemAsync(idle, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    [Fact]
    public async Task ABusySessionEndsAfterEightHoursAsync()
    {
        await using var api = new SignInApi();
        using var member = await StaffAsync(api);
        for (var hours = 0.0; hours < 7.5; hours += 0.25)
        {
            api.Registration.Clock.Advance(TimeSpan.FromMinutes(15));
            using var used = await GetAsync(member.Client, CurrentSession);
            Assert.Equal(HttpStatusCode.OK, used.StatusCode);
        }

        api.Registration.Clock.Advance(TimeSpan.FromMinutes(15));
        using (var last = await GetAsync(member.Client, CurrentSession))
        {
            Assert.Equal(HttpStatusCode.OK, last.StatusCode);
        }

        api.Registration.Clock.Advance(TimeSpan.FromMinutes(15));
        using var over = await GetAsync(member.Client, CurrentSession);
        await AssertProblemAsync(over, HttpStatusCode.Unauthorized, "unauthenticated");
    }

    [Fact]
    public async Task AStaffBearerMeansNothingToTheAppAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        foreach (var route in new[] { "/api/v1/users/me", "/api/v1/discovery/features", "/api/v1/blocks" })
        {
            using var refused = await GetAsync(manager.Client, route);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }
    }

    [Fact]
    public async Task NoStaffRouteExistsWithoutTheTokenServerAsync()
    {
        await using var host = ApiPolicyTests.CreateHost();
        using var client = host.CreateClient();
        using var signIn = await SignInAsync(client, NewStaffAddress(), "123456");
        Assert.Equal(HttpStatusCode.NotFound, signIn.StatusCode);
        using var current = await GetAsync(client, CurrentSession);
        Assert.Equal(HttpStatusCode.Unauthorized, current.StatusCode);
    }
}
