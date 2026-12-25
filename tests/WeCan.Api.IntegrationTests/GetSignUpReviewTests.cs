using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.BanRecordsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetSignUpReview: staff see the earlier ban and what matched, and never a contact.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetSignUpReviewTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await EmptyQueueAsync();
        await using var api = new SignInApi();
        var (email, bannedId) = await GoneAsync(api);
        var id = await AskedAsync(api, email, bannedId);
        using var staff = await StaffAsync(api);

        using (var queue = await GetAsync(staff.Client, Queue))
        {
            var item = Assert.Single((await OkAsync(queue))["items"]!.AsArray())!;
            Assert.Equal("sign_up_review", item["type"]!.GetValue<string>());
            Assert.Equal(id, item["itemId"]!.GetValue<Guid>());
        }

        using var response = await GetAsync(staff.Client, SignUpReviews(id));
        var review = await OkAsync(response);
        Assert.Null(review["accountId"]);
        Assert.Equal("email", Assert.Single(review["matched"]!.AsArray())!.GetValue<string>());
        Assert.Equal("ban", review["ban"]!["type"]!.GetValue<string>());
        Assert.Equal("scam", review["ban"]!["rule"]!.GetValue<string>());
        Assert.Equal("I am a new person.", review["explanation"]!.GetValue<string>());
        Assert.Equal(review["sentAt"]!.GetValue<DateTimeOffset>().AddHours(24),
            review["dueAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal("Test Member", review["bannedBy"]!.GetValue<string>());
        Assert.Equal(Why, review["reason"]!.GetValue<string>());
        Assert.DoesNotContain(email, review.ToJsonString(), StringComparison.OrdinalIgnoreCase);

        // Two years from the day the account was gone, and opening the match is on record.
        Assert.Equal(await OwnerScalarAsync<DateTime>(
                "SELECT deleted_at + interval '24 months' FROM wecan.users WHERE id = $1", bannedId),
            review["keptUntil"]!.GetValue<DateTimeOffset>().UtcDateTime);
        Assert.Equal(1, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.staff_actions WHERE subject_user_id = $1 AND kind = 26 AND staff_id = $2",
            bannedId, staff.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        var (email, bannedId) = await GoneAsync(api);
        var id = await AskedAsync(api, email, bannedId);
        await AssertStaffOnlyAsync(api, client => GetAsync(client, SignUpReviews(id)));
        using var staff = await StaffAsync(api);
        await MissingAsync(staff, Guid.NewGuid());

        // Nobody looks into a case of their own.
        await LinkAsync(staff, bannedId);
        await MissingAsync(staff, id);
        await OwnerAsync("UPDATE wecan.staff_accounts SET app_user_id = NULL WHERE id = $1", staff.Id);

        using var manager = await ManagerAsync(api);
        await DecidedAsync(manager.Client, SignUpReviews(id, "/decision"), Answer("match_stays"));
        await MissingAsync(staff, id);
    }

    private static async Task MissingAsync(Person staff, Guid id)
    {
        using var response = await GetAsync(staff.Client, SignUpReviews(id));
        await AssertProblemAsync(response, HttpStatusCode.NotFound, "not_found");
    }
}
