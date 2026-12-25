using System.Net;
using System.Text.Json.Nodes;
using WeCan.Application.Features.Moderation.Accounts;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountPageApi;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DecideAppeal: somebody else on the team ends the restriction, or leaves it, and the person hears of it.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DecideAppealTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        using var other = await StaffAsync(people.Api);
        await SuspendedAsync(staff, bikash.Id);
        using var browser = people.Api.Browser();
        var accepted = await AppealedAsync(browser, bikash.Email);

        await DecidedAsync(other.Client, Appeals(accepted, "/decision"), Answer(accept: true));

        Assert.Equal(1, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
        Assert.Equal($"29 {other.Id} 0 {Why}", await LastDecisionAsync(bikash.Id));
        Assert.Single(NoticesTo(people.Api, bikash.Email).OfType<ModerationNotice.RestrictionEnded>());
        using (var back = await people.AgainAsync(bikash))
        using (var profile = await DiscoveryProfileApi.ReadAsync(back.Client))
        {
            await OkAsync(profile);
        }

        // Another suspension can be appealed again. Refused, it stays, and the page says so.
        await SuspendedAsync(staff, bikash.Id);
        var refused = await AppealedAsync(browser, bikash.Email);
        await DecidedAsync(other.Client, Appeals(refused, "/decision"), Answer(accept: false));
        Assert.Equal(2, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
        Assert.Equal($"30 {other.Id} 0 {Why}", await LastDecisionAsync(bikash.Id));
        Assert.Single(NoticesTo(people.Api, bikash.Email).OfType<ModerationNotice.AppealRefused>());
        var html = await ProvenAsync(browser, bikash.Email);
        Assert.Contains("The decision stays", html, StringComparison.Ordinal);
        Assert.False(Offers(html, Appeal));

        // The words of the person go twelve months later. The decision stays on record.
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(367));
        Assert.True(await CleanUpAsync(people.Api, "appeal texts") >= 2);
        Assert.Equal(0, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.appeals WHERE user_id = $1 AND text IS NOT NULL", bikash.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        using var manager = await ManagerAsync(people.Api);
        using var second = await ManagerAsync(people.Api);
        await BannedAsync(manager, bikash.Id);
        using var browser = people.Api.Browser();
        var route = Appeals(await AppealedAsync(browser, bikash.Email), "/decision");
        await AssertStaffOnlyAsync(people.Api, client => PostAsync(client, route, Answer(accept: true)));

        // A ban needs a manager with a recent code, and somebody other than who set it.
        await RefusedAsync(staff.Client, route, Answer(accept: true), HttpStatusCode.Forbidden, "forbidden");
        await SignInAgainAsync(people.Api, manager.Client, manager.Email, manager.Secret);
        await RefusedAsync(manager.Client, route, Answer(accept: true), HttpStatusCode.Conflict, "other_person_needed");
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(10));
        await RefusedAsync(second.Client, route, Answer(accept: true), HttpStatusCode.Forbidden,
            "confirmation_required");
        await SignInAgainAsync(people.Api, second.Client, second.Email, second.Secret);
        await RefusedAsync(second.Client, route, new JsonObject { ["reason"] = Why }, HttpStatusCode.BadRequest,
            "invalid_input", "accept");
        await RefusedAsync(second.Client, route, Answer(accept: true, reason: ""), HttpStatusCode.BadRequest,
            "invalid_input", "reason");
        await LinkAsync(second, bikash.Id);
        await RefusedAsync(second.Client, route, Answer(accept: true), HttpStatusCode.Forbidden, "conflict_of_interest");
        await OwnerAsync("UPDATE wecan.staff_accounts SET app_user_id = NULL WHERE id = $1", second.Id);
        Assert.Equal(6, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));

        // An appeal is decided once.
        await DecidedAsync(second.Client, route, Answer(accept: false));
        await RefusedAsync(second.Client, route, Answer(accept: true), HttpStatusCode.NotFound, "not_found");
        Assert.Equal(6, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
    }

    [Fact]
    public async Task AnAcceptedAppealNeverCancelsADeletionAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.HiddenAsync();
        using var staff = await StaffAsync(people.Api);
        using var other = await StaffAsync(people.Api);
        await SuspendedAsync(staff, bikash.Id);
        using var browser = people.Api.Browser();
        var appeal = await AppealedAsync(browser, bikash.Email);
        using (var deleted = await SubmitAsync(browser, await ProvenAsync(browser, bikash.Email), Deletion,
            ("confirm", "yes")))
        {
            await HtmlAsync(deleted);
        }

        await DecidedAsync(other.Client, Appeals(appeal, "/decision"), Answer(accept: true));
        Assert.Equal(4, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));

        // Now the person keeps an account without a restriction.
        using var kept = await SubmitAsync(browser, await ProvenAsync(browser, bikash.Email), Cancellation);
        Assert.Contains("Open the WeCan app to sign in", await HtmlAsync(kept), StringComparison.Ordinal);
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(people.Api.Registration, bikash.Id));
    }

    private static JsonObject Answer(bool accept, string reason = Why) =>
        new() { ["accept"] = accept, ["reason"] = reason };
}
