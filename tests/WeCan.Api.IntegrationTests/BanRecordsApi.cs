using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountPageApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Bans somebody, deletes their account, and signs up again with what they left behind.</summary>
internal static class BanRecordsApi
{
    public const string Review = "/api/v1/registration/review";

    /// <summary>
    /// Registers a person by email, bans them and completes the deletion they ask for on the account page.
    /// </summary>
    public static async Task<(string Email, Guid UserId)> GoneAsync(SignInApi api)
    {
        var (email, userId) = await api.RegisterAsync();
        await GoneAsync(api, email, userId);
        return (email, userId);
    }

    public static async Task GoneAsync(SignInApi api, string login, Guid userId)
    {
        using (var manager = await ManagerAsync(api))
        {
            await BannedAsync(manager, userId);
        }

        using var browser = api.Browser();
        using (var deleted = await SubmitAsync(browser, await ProvenAsync(browser, login), Deletion, ("confirm", "yes")))
        {
            await HtmlAsync(deleted);
        }

        await CompletedAsync(api, userId);
    }

    /// <summary>Lets the recovery window pass and completes the deletion.</summary>
    public static async Task CompletedAsync(SignInApi api, Guid userId)
    {
        api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(api.Registration);
        Assert.Equal(5, await AccountDeletionApi.StatusAsync(api.Registration, userId));
    }

    /// <summary>A sign-up with this address that lacks only its last step.</summary>
    public static async Task<HttpClient> ReadyAsync(SignInApi api, string email)
    {
        // Another code to the same address needs a minute.
        api.Registration.Clock.Advance(TimeSpan.FromMinutes(2));
        var client = api.Registration.Host.CreateClient();
        await RegistrationCompletionApi.ReadyAsync(api.Registration, client, NewUsername(), email);
        return client;
    }

    /// <summary>Asserts that the last step is stopped and tells only where the review stands.</summary>
    public static async Task StoppedAsync(HttpClient client, string review)
    {
        using var response = await CompleteAsync(client);
        var problem = await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.Conflict,
            "review_required");
        Assert.Equal(review, problem["reviewStatus"]!.GetValue<string>());
        Assert.DoesNotContain("ban", problem.ToJsonString(), StringComparison.OrdinalIgnoreCase);
    }

    public static async Task OpenedAsync(HttpClient client)
    {
        using var response = await CompleteAsync(client);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    public static Task<HttpResponseMessage> AskAsync(HttpClient client, string? explanation = "I am a new person.") =>
        RegistrationApi.PostAsync(client, Review, new JsonObject { ["explanation"] = explanation }.ToJsonString());

    /// <summary>A stopped sign-up with this address whose review waits. Returns the review.</summary>
    public static async Task<Guid> AskedAsync(SignInApi api, string email, Guid bannedId)
    {
        using var client = await ReadyAsync(api, email);
        await StoppedAsync(client, "none");
        using var asked = await AskAsync(client);
        Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);
        return await ReviewOfAsync(bannedId);
    }

    /// <summary>The match with this banned person that waits.</summary>
    public static Task<Guid> ReviewOfAsync(Guid bannedId) => OwnerScalarAsync<Guid>("""
        SELECT v.id FROM wecan.sign_up_reviews v JOIN wecan.account_restrictions r ON r.id = v.restriction_id
        WHERE r.user_id = $1 AND v.decided_at IS NULL
        """, bannedId);

    /// <summary>How many codes are kept about this banned person.</summary>
    public static Task<long> CodesAsync(Guid bannedId) => OwnerScalarAsync<long>("""
        SELECT count(*) FROM wecan.ban_identifiers i JOIN wecan.account_restrictions r ON r.id = i.restriction_id
        WHERE r.user_id = $1
        """, bannedId);

    public static JsonObject Answer(string answer, string reason = Why) =>
        new() { ["answer"] = answer, ["reason"] = reason };
}
