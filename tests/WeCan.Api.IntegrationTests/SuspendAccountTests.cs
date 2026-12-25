using System.Net;
using System.Text.Json.Nodes;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Application.Features.Users.AccountDeactivation;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SuspendAccount: signed out, hidden and locked out until the end, on every way back.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SuspendAccountTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        await DecidedAsync(staff.Client, Account(bikash.Id, "/suspension"), Suspension(7));
        Assert.Equal(2, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
        Assert.False(await IsVisibleAsync(people.Api.Registration, bikash.Id));
        Assert.Equal($"9 {staff.Id} 1 {Why}", await LastDecisionAsync(bikash.Id));
        var suspended = Assert.IsType<ModerationNotice.Suspended>(Assert.Single(NoticesTo(people.Api, bikash.Email)));
        Assert.Equal(people.Api.Registration.Clock.GetUtcNow().AddDays(7), suspended.EndsAt);

        // The token of the phone stops at once, and a new sign-in is refused.
        using (var closed = await DiscoveryProfileApi.ReadAsync(bikash.Client))
        {
            await SessionsApi.AssertUnauthenticatedAsync(closed);
        }

        await AssertCannotSignInAsync(people.Api, bikash.Email);

        // Shortly before the end nothing changes. After it the person comes back, still hidden.
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(7) - TimeSpan.FromMinutes(1));
        await ModerationApi.CleanUpAsync(people.Api, "suspensions");
        Assert.Equal(2, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        await Task.WhenAll(ModerationApi.CleanUpAsync(people.Api, "suspensions"),
            ModerationApi.CleanUpAsync(people.Api, "suspensions"));
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
        Assert.Single(NoticesTo(people.Api, bikash.Email).OfType<ModerationNotice.RestrictionEnded>());
        using var back = await people.AgainAsync(bikash);
        await AppearAsync(back.Client);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.VisibleAsync();
        var route = Account(bikash.Id, "/suspension");
        await AssertStaffOnlyAsync(people.Api, client => PostAsync(client, route, Suspension()));

        using var staff = await StaffAsync(people.Api);
        foreach (var days in new[] { 0, -1, 91 })
        {
            await RefusedAsync(staff.Client, route, Suspension(days), HttpStatusCode.BadRequest, "invalid_input",
                "days");
        }

        await RefusedAsync(staff.Client, route, Suspension(rule: "other"), HttpStatusCode.BadRequest,
            "invalid_input", "rule");
        await RefusedAsync(staff.Client, route, Suspension(caseId: Guid.NewGuid()), HttpStatusCode.NotFound,
            "not_found");
        await RefusedAsync(staff.Client, Account(Guid.NewGuid(), "/suspension"), Suspension(),
            HttpStatusCode.NotFound, "not_found");
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));

        await DecidedAsync(staff.Client, route, Suspension());
        await RefusedAsync(staff.Client, route, Suspension(), HttpStatusCode.Conflict, "already_restricted");

        using var friend = await people.HiddenAsync();
        await LinkAsync(staff, friend.Id);
        await RefusedAsync(staff.Client, Account(friend.Id, "/suspension"), Suspension(), HttpStatusCode.Forbidden,
            "conflict_of_interest");
    }

    [Fact]
    public async Task ComingBackDoesNotAvoidASuspensionAsync()
    {
        await using var api = new SignInApi();
        using var staff = await StaffAsync(api);

        // Deactivated before the suspension: the choice to reactivate leads to a suspended account.
        var (email, userId) = await api.RegisterAsync();
        await AccountDeactivationApi.DeactivatedAsync(api.Registration, email);
        await DecidedAsync(staff.Client, Account(userId, "/suspension"), Suspension());
        Assert.Equal(3, await AccountDeletionApi.StatusAsync(api.Registration, userId));
        using var browser = api.Browser();
        using var page = await SignInApi.SignInAsync(browser, email);
        var fields = await AccountDeactivationApi.ChoiceAsync(page);
        using var answered = await AccountDeletionApi.ChooseAsync(browser, fields, "reactivate");
        Assert.Equal(2, await AccountDeletionApi.StatusAsync(api.Registration, userId));
        Assert.Equal(0, await api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.user_sessions WHERE user_id = $1 AND revoked_at IS NULL", userId));
        Assert.DoesNotContain(api.Registration.Sender.DeactivationNotices, notice =>
            string.Equals(notice.Email, email, StringComparison.OrdinalIgnoreCase)
            && notice.Notice == DeactivationNotice.Reactivated);
        await AssertCannotSignInAsync(api, email);

        // The database refuses every other way as well.
        await OwnerAsync("UPDATE wecan.users SET status = 1 WHERE id = $1", userId);
        Assert.Equal(2, await AccountDeletionApi.StatusAsync(api.Registration, userId));
    }

    private static async Task AssertCannotSignInAsync(SignInApi api, string email)
    {
        using var browser = api.Browser();
        using var refused = await SignInApi.SignInAsync(browser, email);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Contains("This account is suspended", await refused.Content.ReadAsStringAsync(),
            StringComparison.Ordinal);
    }
}
