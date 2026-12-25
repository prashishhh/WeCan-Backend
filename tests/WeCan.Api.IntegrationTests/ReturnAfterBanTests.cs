using System.Net;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Infrastructure.Features.Moderation.BanRecords;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.BanRecordsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>What is kept after a ban, whom it stops, whom it never stops, and when it is gone (decision C41).</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ReturnAfterBanTests
{
    [Fact]
    public async Task APhoneNumberAloneStopsNobodyAsync()
    {
        await using var api = new SignInApi();
        var (phone, bannedId) = await api.RegisterByPhoneAsync();
        await GoneAsync(api, phone, bannedId);

        // The number belongs to somebody new, whose account works at once. Staff only get a note.
        var username = RegistrationCompletionApi.NewUsername();
        using var client = api.Registration.Host.CreateClient();
        await RegistrationProfileApi.AuthenticateByPhoneAsync(api.Registration, client, phone);
        await GoogleSignInApi.FillStepsAsync(client, username);
        await OpenedAsync(client);
        var newId = await OwnerScalarAsync<Guid>("SELECT id FROM wecan.users WHERE username = $1", username);
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(api.Registration, newId));

        var id = await ReviewOfAsync(bannedId);
        using var manager = await ManagerAsync(api);
        using (var opened = await GetAsync(manager.Client, SignUpReviews(id)))
        {
            var review = await OkAsync(opened);
            Assert.Equal(newId, review["accountId"]!.GetValue<Guid>());
            Assert.Equal("phone", Assert.Single(review["matched"]!.AsArray())!.GetValue<string>());
            Assert.Null(review["explanation"]);
        }

        // Even a match that stays changes nothing for the account. A number that moved on is forgotten.
        await DecidedAsync(manager.Client, SignUpReviews(id, "/decision"), Answer("match_stays"));
        Assert.Equal(1, await AccountDeletionApi.StatusAsync(api.Registration, newId));
        Assert.Equal(1, await CodesAsync(bannedId));

        // The note goes with the new account.
        await AccountDeletionApi.ScheduleAsync(api.Registration, phone);
        await CompletedAsync(api, newId);
        Assert.Equal(0, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.sign_up_reviews WHERE user_id = $1", newId));
    }

    [Fact]
    public async Task AGoogleAccountIsRecognizedWithoutItsAddressAsync()
    {
        await using var google = new GoogleSignInApi();
        var person = GoogleSignInApi.NewPerson();
        var bannedId = await google.SignUpAsync(person);
        await OwnerAsync("""
            INSERT INTO wecan.account_restrictions (id, user_id, kind, rule, started_at)
            VALUES (gen_random_uuid(), $1, 2, 3, now())
            """, bannedId);
        await OwnerAsync("""
            UPDATE wecan.users SET status = 4, deletion_requested_at = $2, deletion_due_at = $2 + interval '30 days'
            WHERE id = $1
            """, bannedId, google.Registration.Clock.GetUtcNow());
        google.Registration.Clock.Advance(TimeSpan.FromDays(31));
        await AccountDeletionApi.CompleteDueAsync(google.Registration);
        Assert.Equal(2, await CodesAsync(bannedId));

        // The same Google account with another address at Google, and another Google account with the same address.
        await StoppedAsync(person with { Email = RegistrationApi.NewAddress("Google") });
        await StoppedAsync(GoogleSignInApi.NewPerson() with { Email = person.Email });

        async Task StoppedAsync(FakeGoogle.Person back)
        {
            using var browser = google.Browser();
            using var app = google.Registration.Host.CreateClient();
            await google.StartSignUpAsync(browser, app, back);
            await GoogleSignInApi.FillStepsAsync(app, RegistrationCompletionApi.NewUsername());
            using var stopped = await GoogleSignInApi.CompleteWithoutPasswordAsync(app);
            await AssertProblemAsync(stopped, HttpStatusCode.Conflict, "review_required");
        }
    }

    [Fact]
    public async Task OnlyKeyedCodesAreKeptAndForTwoYearsAsync()
    {
        await using var api = new SignInApi();
        var (email, bannedId) = await GoneAsync(api);
        var code = await OwnerScalarAsync<byte[]>("""
            SELECT i.identifier_code FROM wecan.ban_identifiers i
            JOIN wecan.account_restrictions r ON r.id = i.restriction_id WHERE r.user_id = $1
            """, bannedId);
        // A plain hash could be found by trying addresses. This one needs the key, which is not in the database.
        Assert.NotEqual(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(email.ToUpperInvariant())), code);
        Assert.Equal(new BanCodes(isOn: true, TokenServerHost.BanKey, keptForMonths: null, verificationKey: null)
            .Of(Domain.Features.Moderation.BanIdentifierKind.Email, email.ToUpperInvariant()), code);

        api.Registration.Clock.Advance(TimeSpan.FromDays(700));
        await CleanUpAsync(api, "ban records");
        await CleanUpAsync(api, "old records");
        Assert.Equal(1, await CodesAsync(bannedId));

        // From the day it expires it no longer counts, even before the hourly tidying removed it.
        api.Registration.Clock.Advance(TimeSpan.FromDays(32));
        using (var client = await ReadyAsync(api, email))
        {
            await OpenedAsync(client);
        }

        Assert.True(await CleanUpAsync(api, "ban records") >= 1);
        Assert.Equal(0, await CodesAsync(bannedId));
        Assert.True(await CleanUpAsync(api, "old records") >= 1);
        Assert.Equal(0, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.account_restrictions WHERE user_id = $1", bannedId));
        // The decision itself stays on record, without a person.
        Assert.Equal(1, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.staff_actions WHERE subject_user_id = $1 AND kind = 10", bannedId));
    }

    [Fact]
    public async Task ALiftedBanASuspensionAndAnOrdinaryDeletionLeaveNothingAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        var (lifted, liftedId) = await api.RegisterAsync();
        var (suspended, suspendedId) = await api.RegisterAsync();
        var (ordinary, ordinaryId) = await api.RegisterAsync();
        await AccountDeletionApi.ScheduleAsync(api.Registration, lifted);
        await AccountDeletionApi.ScheduleAsync(api.Registration, suspended);
        await AccountDeletionApi.ScheduleAsync(api.Registration, ordinary);
        await AccountPageApi.BannedAsync(manager, liftedId);
        await DecidedAsync(manager.Client, Account(suspendedId, "/suspension"), Suspension(90));
        await DecidedAsync(manager.Client, Account(liftedId, "/restriction-lift"), Reason("A mistake"));

        await CompletedAsync(api, ordinaryId);
        foreach (var (email, userId) in new[]
            { (lifted, liftedId), (suspended, suspendedId), (ordinary, ordinaryId) })
        {
            Assert.Equal(5, await AccountDeletionApi.StatusAsync(api.Registration, userId));
            Assert.Equal(0, await CodesAsync(userId));
            using var client = await ReadyAsync(api, email);
            await OpenedAsync(client);
        }
    }

    [Fact]
    public async Task SwitchedOffNothingIsKeptOrComparedAsync()
    {
        await using var api = new SignInApi(services: services => services.AddSingleton(
            new BanCodes(isOn: false, base64Key: null, keptForMonths: null, verificationKey: null)));
        var (email, bannedId) = await GoneAsync(api);
        Assert.Equal(0, await CodesAsync(bannedId));
        using var client = await ReadyAsync(api, email);
        using (var asked = await AskAsync(client))
        {
            await AssertProblemAsync(asked, HttpStatusCode.Conflict, "review_not_needed");
        }

        await OpenedAsync(client);
    }

    [Fact]
    public async Task ClosedReportsGoAfterTwoYearsAndOpenOnesStayAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using var manager = await ManagerAsync(people.Api);
        var closed = await ReportedAsync(asha.Client, bikash.Id);
        var open = await ReportedAsync(asha.Client, chandra.Id);
        await DecidedAsync(manager.Client, Dismissal(closed), Dismiss());

        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(700));
        await CleanUpAsync(people.Api, "old records");
        Assert.Equal("1 1", await ReportsAsync());
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(32));
        await CleanUpAsync(people.Api, "old records");
        Assert.Equal("0 1", await ReportsAsync());

        Task<string> ReportsAsync() => OwnerScalarAsync<string>("""
            SELECT concat_ws(' ', count(*) FILTER (WHERE case_id = $1), count(*) FILTER (WHERE case_id = $2))
            FROM wecan.reports
            """, closed, open);
    }

    [Theory]
    [InlineData("short", "24")]
    [InlineData("same", "24")]
    [InlineData("good", "0")]
    [InlineData("good", "61")]
    public void AWrongSettingStopsTheStart(string key, string months)
    {
        var verification = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var chosen = key switch
        {
            "short" => Convert.ToBase64String(RandomNumberGenerator.GetBytes(31)),
            "same" => verification,
            _ => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        };
        Assert.Throws<InvalidOperationException>(() => new BanCodes(isOn: true, chosen,
            int.Parse(months, System.Globalization.CultureInfo.InvariantCulture), verification));
    }
}
