using System.Net;
using System.Text.Json.Nodes;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Domain.Features.Safety;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>BanAccount: only a manager with a recent code, for good.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class BanAccountTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        using var manager = await ManagerAsync(people.Api);
        var caseId = await ReportedAsync(asha.Client, bikash.Id, "unsafe_activity");
        // The member of the team suspends, and the manager decides on the ban later.
        await DecidedAsync(staff.Client, Account(bikash.Id, "/suspension"), Suspension(90));
        await DecidedAsync(manager.Client, Account(bikash.Id, "/ban"), Decision("unsafe_activity", caseId));
        Assert.Equal(6, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
        Assert.Equal("closed 3 0", await CaseStateAsync(caseId));
        Assert.Equal($"10 {manager.Id} 4 {Why}", await LastDecisionAsync(bikash.Id));
        Assert.Contains(new ModerationNotice.Banned(ReportReason.UnsafeActivity),
            NoticesTo(people.Api, bikash.Email));

        // The end of the earlier suspension does not matter any more.
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(91));
        await ModerationApi.CleanUpAsync(people.Api, "suspensions");
        Assert.Equal(6, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        var route = Account(bikash.Id, "/ban");
        await AssertManagerOnlyAsync(people.Api, client => PostAsync(client, route, Decision()));
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));

        using var manager = await ManagerAsync(people.Api);
        await RefusedAsync(manager.Client, route, Decision(reason: " "), HttpStatusCode.BadRequest, "invalid_input",
            "reason");
        await DecidedAsync(manager.Client, route, Decision());
        await RefusedAsync(manager.Client, route, Decision(), HttpStatusCode.Conflict, "already_restricted");
        await RefusedAsync(manager.Client, Account(bikash.Id, "/suspension"), Suspension(), HttpStatusCode.Conflict,
            "already_restricted");

        using var own = await people.HiddenAsync();
        await LinkAsync(manager, own.Id);
        await RefusedAsync(manager.Client, Account(own.Id, "/ban"), Decision(), HttpStatusCode.Forbidden,
            "conflict_of_interest");
    }
}
