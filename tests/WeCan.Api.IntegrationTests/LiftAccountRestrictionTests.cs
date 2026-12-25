using System.Net;
using System.Text.Json.Nodes;
using WeCan.Application.Features.Moderation.Accounts;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>LiftAccountRestriction: staff end a suspension early, and only a manager takes a ban back.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class LiftAccountRestrictionTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        using var manager = await ManagerAsync(people.Api);
        await DecidedAsync(staff.Client, Account(bikash.Id, "/suspension"), Suspension());
        await DecidedAsync(staff.Client, Account(bikash.Id, "/restriction-lift"), Reason("A mistake"));
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
        Assert.Equal($"11 {staff.Id} 0 A mistake", await LastDecisionAsync(bikash.Id));
        Assert.Single(NoticesTo(people.Api, bikash.Email).OfType<ModerationNotice.RestrictionEnded>());

        await DecidedAsync(manager.Client, Account(bikash.Id, "/ban"), Decision());
        await DecidedAsync(manager.Client, Account(bikash.Id, "/restriction-lift"), Reason("Appeal accepted"));
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
        using var back = await people.AgainAsync(bikash);
        using var profile = await DiscoveryProfileApi.ReadAsync(back.Client);
        await OkAsync(profile);
    }

    [Fact]
    public async Task AnAccountSuspendedBeforeStaffHadARecordIsTakenOverAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", bikash.Id);
        await RefusedAsync(staff.Client, Account(bikash.Id, "/restriction-lift"), Reason(), HttpStatusCode.Conflict,
            "not_restricted");

        // The rollout: staff suspend it once more with a reason. It then has an end, a notice and a record.
        await DecidedAsync(staff.Client, Account(bikash.Id, "/suspension"), Suspension());
        Assert.Equal(2, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
        Assert.Single(NoticesTo(people.Api, bikash.Email).OfType<ModerationNotice.Suspended>());
        await DecidedAsync(staff.Client, Account(bikash.Id, "/restriction-lift"), Reason("Nothing found"));
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        var route = Account(bikash.Id, "/restriction-lift");
        await AssertStaffOnlyAsync(people.Api, client => PostAsync(client, route, Reason()));

        using var staff = await StaffAsync(people.Api);
        await RefusedAsync(staff.Client, route, Reason(), HttpStatusCode.Conflict, "not_restricted");
        await RefusedAsync(staff.Client, route, Reason(""), HttpStatusCode.BadRequest, "invalid_input", "reason");
        await RefusedAsync(staff.Client, Account(Guid.NewGuid(), "/restriction-lift"), Reason(),
            HttpStatusCode.NotFound, "not_found");

        using var manager = await ManagerAsync(people.Api);
        await DecidedAsync(manager.Client, Account(bikash.Id, "/ban"), Decision());
        await RefusedAsync(staff.Client, route, Reason(), HttpStatusCode.Forbidden, "forbidden");
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(10));
        await RefusedAsync(manager.Client, route, Reason(), HttpStatusCode.Forbidden, "confirmation_required");
        Assert.Equal(6, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
        await LinkAsync(staff, bikash.Id);
        await RefusedAsync(staff.Client, route, Reason(), HttpStatusCode.Forbidden, "conflict_of_interest");
    }
}
