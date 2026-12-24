using System.Net;
using System.Text.Json.Nodes;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>WarnAccount: the person learns the rule in the app and by email, and nothing else changes.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class WarnAccountTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var caseId = await ReportedAsync(asha.Client, bikash.Id);
        await DecidedAsync(staff.Client, Account(bikash.Id, "/warnings"), Decision("scam", caseId));
        Assert.Equal("closed 3 0", await CaseStateAsync(caseId));
        Assert.Equal($"8 {staff.Id} 3 {Why}", await LastDecisionAsync(bikash.Id));
        Assert.True(await IsVisibleAsync(people.Api.Registration, bikash.Id));
        Assert.Equal([new ModerationNotice.Warned(ReportReason.Scam)], NoticesTo(people.Api, bikash.Email));

        await people.DispatchAsync();
        var item = Assert.Single(await ItemsAsync(NotificationsAsync(bikash.Client)))!;
        Assert.Equal("warning_received", item["type"]!.GetValue<string>());

        // A person can be warned again, also about a case that is closed.
        await DecidedAsync(staff.Client, Account(bikash.Id, "/warnings"), Decision("harassment", caseId));
    }

    [Fact]
    public async Task ADeletedAccountKeepsNoNoticeButItsRecordStaysAsync()
    {
        await using var api = new SignInApi();
        using var staff = await StaffAsync(api);
        var (email, userId) = await api.RegisterAsync();
        await DecidedAsync(staff.Client, Account(userId, "/warnings"), Decision());
        await AccountDeletionApi.ScheduleAsync(api.Registration, email);
        await DecidedAsync(staff.Client, Account(userId, "/suspension"), Suspension(90));
        api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));

        Assert.True(await AccountDeletionApi.CompleteDueAsync(api.Registration) >= 1);

        Assert.Equal(5, await AccountDeletionApi.StatusAsync(api.Registration, userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.account_notices WHERE user_id = $1", userId));
        // Deleting an account neither ends the restriction nor hides what staff decided.
        Assert.Equal(1, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.account_restrictions WHERE user_id = $1 AND ended_at IS NULL", userId));
        Assert.Equal(2, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.staff_actions WHERE subject_user_id = $1", userId));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        await AssertStaffOnlyAsync(people.Api,
            client => PostAsync(client, Account(bikash.Id, "/warnings"), Decision()));

        using var staff = await StaffAsync(people.Api);
        var route = Account(bikash.Id, "/warnings");
        await RefusedAsync(staff.Client, route, Decision("rude"), HttpStatusCode.BadRequest, "invalid_input", "rule");
        await RefusedAsync(staff.Client, route, Decision(reason: "\u202Ehidden"), HttpStatusCode.BadRequest,
            "invalid_input", "reason");
        await RefusedAsync(staff.Client, Account(Guid.NewGuid(), "/warnings"), Decision(), HttpStatusCode.NotFound,
            "not_found");
        // The case is about somebody else.
        var other = await ReportedAsync(bikash.Client, asha.Id);
        await RefusedAsync(staff.Client, route, Decision(caseId: other), HttpStatusCode.NotFound, "not_found");
        Assert.Equal("open 0 1", await CaseStateAsync(other));

        await LinkAsync(staff, bikash.Id);
        await RefusedAsync(staff.Client, route, Decision(), HttpStatusCode.Forbidden, "conflict_of_interest");
        Assert.Empty(NoticesTo(people.Api, bikash.Email));
        Assert.Equal(0, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.account_notices WHERE user_id = $1", bikash.Id));
    }
}
