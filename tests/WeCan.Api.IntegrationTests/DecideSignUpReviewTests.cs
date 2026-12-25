using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.BanRecordsApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DecideSignUpReview: a manager lets the person in, keeps the match, or ends the ban.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DecideSignUpReviewTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, bannedId) = await GoneAsync(api);

        // The match stays, and so does the stop.
        await DecideAsync(await AskedAsync(api, email, bannedId), "match_stays", 32);
        using (var client = await ReadyAsync(api, email))
        {
            await StoppedAsync(client, "refused");
        }

        // The words of the person go twelve months later. The code stays until its own time is over.
        api.Registration.Clock.Advance(TimeSpan.FromDays(367));
        Assert.True(await CleanUpAsync(api, "ban records") >= 1);
        Assert.Equal(0, await OwnerScalarAsync<long>("""
            SELECT count(*) FROM wecan.sign_up_reviews v JOIN wecan.account_restrictions r ON r.id = v.restriction_id
            WHERE r.user_id = $1 AND v.explanation IS NOT NULL
            """, bannedId));
        Assert.Equal(1, await CodesAsync(bannedId));

        // Somebody else has the address now: its code goes, the ban stays, and the person can sign up.
        await DecideAsync(await AskedAsync(api, email, bannedId), "different_person", 31);
        Assert.Equal(0, await CodesAsync(bannedId));
        Assert.True(await OwnerScalarAsync<bool>(
            "SELECT ended_at IS NULL FROM wecan.account_restrictions WHERE user_id = $1", bannedId));
        using (var client = await ReadyAsync(api, email))
        {
            await OpenedAsync(client);
        }

        // The end of a ban removes everything that was kept about it.
        var (other, otherId) = await GoneAsync(api);
        var review = await AskedAsync(api, other, otherId);
        (bannedId, email) = (otherId, other);
        await DecideAsync(review, "ban_ends", 11);
        Assert.Equal(0, await OwnerScalarAsync<long>("""
            SELECT (SELECT count(*) FROM wecan.sign_up_reviews WHERE id = $2)
                 + (SELECT count(*) FROM wecan.ban_records b JOIN wecan.account_restrictions r ON r.id = b.restriction_id
                    WHERE r.user_id = $1 OR r.ended_at IS NOT NULL)
            """, otherId, review));
        using (var client = await ReadyAsync(api, email))
        {
            await OpenedAsync(client);
        }

        async Task DecideAsync(Guid id, string answer, int recorded)
        {
            using var manager = await ManagerAsync(api);
            await DecidedAsync(manager.Client, SignUpReviews(id, "/decision"), Answer(answer));
            Assert.Equal($"{recorded} {manager.Id} 0 {Why}", await LastDecisionAsync(bannedId));
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (email, bannedId) = await api.RegisterAsync();
        using var first = await ManagerAsync(api);
        await AccountPageApi.BannedAsync(first, bannedId);
        using (var browser = api.Browser())
        using (var deleted = await AccountPageApi.SubmitAsync(browser, await AccountPageApi.ProvenAsync(browser, email),
            AccountPageApi.Deletion, ("confirm", "yes")))
        {
            Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        }

        await CompletedAsync(api, bannedId);
        var route = SignUpReviews(await AskedAsync(api, email, bannedId), "/decision");
        await AssertManagerOnlyAsync(api, client => PostAsync(client, route, Answer("match_stays")));

        // Somebody other than who set the ban answers, as with an appeal.
        await SignInAgainAsync(api, first.Client, first.Email, first.Secret);
        await RefusedAsync(first.Client, route, Answer("ban_ends"), HttpStatusCode.Conflict, "other_person_needed");

        using var second = await ManagerAsync(api);
        await RefusedAsync(second.Client, route, Answer("let_in"), HttpStatusCode.BadRequest, "invalid_input", "answer");
        await RefusedAsync(second.Client, route, Answer("ban_ends", reason: ""), HttpStatusCode.BadRequest,
            "invalid_input", "reason");
        await RefusedAsync(second.Client, SignUpReviews(Guid.NewGuid(), "/decision"), Answer("ban_ends"),
            HttpStatusCode.NotFound, "not_found");
        await LinkAsync(second, bannedId);
        await RefusedAsync(second.Client, route, Answer("ban_ends"), HttpStatusCode.Forbidden, "conflict_of_interest");
        await OwnerAsync("UPDATE wecan.staff_accounts SET app_user_id = NULL WHERE id = $1", second.Id);
        Assert.Equal(1, await CodesAsync(bannedId));

        // A match is answered once.
        await DecidedAsync(second.Client, route, Answer("match_stays"));
        await RefusedAsync(second.Client, route, Answer("ban_ends"), HttpStatusCode.NotFound, "not_found");
    }
}
