using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.BanRecordsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RequestSignUpReview: a person whose sign-up was stopped asks the team to look at it.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RequestSignUpReviewTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        var (email, bannedId) = await GoneAsync(api);

        // Another spelling of the address is the same address.
        using var client = await ReadyAsync(api, email.ToUpperInvariant());
        await StoppedAsync(client, "none");
        using (var asked = await AskAsync(client, "  I am a new person.  "))
        {
            Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);
        }

        // Nothing was created, and the draft is still there. Asking twice leaves one review.
        await StoppedAsync(client, "waiting");
        using (var again = await AskAsync(client, "Please hurry."))
        {
            Assert.Equal(HttpStatusCode.Accepted, again.StatusCode);
        }

        Assert.Equal("I am a new person.", await OwnerScalarAsync<string>(
            "SELECT explanation FROM wecan.sign_up_reviews WHERE id = $1", await ReviewOfAsync(bannedId)));
        Assert.Equal(0, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.users WHERE normalized_email = $1", email.ToUpperInvariant()));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (email, bannedId) = await GoneAsync(api);
        using (var anonymous = api.Registration.Host.CreateClient())
        using (var refused = await AskAsync(anonymous))
        {
            await AssertProblemAsync(refused, HttpStatusCode.Unauthorized, "verification_required");
        }

        // Somebody whose contact was never banned has nothing to ask.
        using (var other = await ReadyAsync(api, RegistrationApi.NewAddress()))
        {
            using var needless = await AskAsync(other);
            await AssertProblemAsync(needless, HttpStatusCode.Conflict, "review_not_needed");
            await OpenedAsync(other);
        }

        using (var client = await ReadyAsync(api, email))
        {
            foreach (var words in new[] { null, " ", new string('a', 1_001) })
            {
                using var empty = await AskAsync(client, words);
                await AssertProblemAsync(empty, HttpStatusCode.BadRequest, "invalid_input");
            }

            using var asked = await AskAsync(client);
            Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);
        }

        // After a refusal the person waits 30 days before the next request.
        using (var manager = await ManagerAsync(api))
        {
            await DecidedAsync(manager.Client, SignUpReviews(await ReviewOfAsync(bannedId), "/decision"),
                Answer("match_stays"));
        }

        using (var client = await ReadyAsync(api, email))
        {
            await StoppedAsync(client, "refused");
            using var early = await AskAsync(client);
            await AssertProblemAsync(early, HttpStatusCode.Conflict, "review_refused");
        }

        api.Registration.Clock.Advance(TimeSpan.FromDays(30));
        await AskedAsync(api, email, bannedId);
    }
}
