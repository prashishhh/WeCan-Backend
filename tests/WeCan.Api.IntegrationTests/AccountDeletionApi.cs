using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Users.CompleteAccountDeletions;
using Xunit;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that ask for, answer and complete the deletion of an account.</summary>
internal static class AccountDeletionApi
{
    public const string Route = "/api/v1/account/deletion";

    /// <summary>The scope the app asks for on its "Delete account" screen.</summary>
    public const string Scope = "profile:read account:delete offline_access";

    /// <summary>Signs in with the password, asking for the given scope, and returns the token response.</summary>
    public static async Task<JsonObject> TokensAsync(HttpClient browser, string login, string scope = Scope)
    {
        var hidden = await SignInApi.OpenAsync(browser, ("scope", scope));
        using var response = await SignInApi.SubmitAsync(browser, hidden, login, RegistrationCompletionApi.StrongPassword);
        using var redeemed = await SignInApi.RedeemAsync(browser, SignInApi.ReturnParameters(response)["code"]);
        Assert.Equal(HttpStatusCode.OK, redeemed.StatusCode);
        return await RegistrationApi.ReadObjectAsync(redeemed);
    }

    /// <summary>An API client that presents the access token from a token response.</summary>
    public static HttpClient Client(RegistrationApi api, JsonObject tokens)
    {
        var client = api.Host.CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", tokens["access_token"]!.GetValue<string>());
        return client;
    }

    /// <summary>Asks for the deletion of the caller's account.</summary>
    public static Task<HttpResponseMessage> RequestAsync(HttpClient client) =>
        client.PostAsync(new Uri(Route, UriKind.Relative), content: null);

    /// <summary>Signs in with the password and asks for deletion, which must be accepted.</summary>
    public static async Task<JsonObject> ScheduleAsync(RegistrationApi api, string login)
    {
        using var browser = TokenServerHost.Client(api.Host);
        using var client = Client(api, await TokensAsync(browser, login));
        using var response = await RequestAsync(client);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return await RegistrationApi.ReadObjectAsync(response);
    }

    /// <summary>The hidden fields of the "This account will be deleted" page, which must be the answer.</summary>
    public static async Task<List<KeyValuePair<string, string>>> ChoiceAsync(HttpResponseMessage page)
    {
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("This account will be deleted", html, StringComparison.Ordinal);
        Assert.Contains("value=\"keep-account\"", html, StringComparison.Ordinal);
        var fields = SignInApi.HiddenFields(html);
        Assert.Contains(fields, field => field.Key == "deletion");
        return fields;
    }

    /// <summary>Posts the choice with the button pressed.</summary>
    public static Task<HttpResponseMessage> ChooseAsync(HttpClient browser,
        IEnumerable<KeyValuePair<string, string>> fields, string action) =>
        SignInApi.PostAsync(browser, [.. fields, new("action", action)]);

    /// <summary>Runs the deletion job once, as the hosted service does, and returns how many accounts it deleted.</summary>
    public static async Task<int> CompleteDueAsync(RegistrationApi api)
    {
        await using var scope = api.Host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<CompleteAccountDeletionsHandler>()
            .HandleAsync(CancellationToken.None);
    }

    /// <summary>The status of an account.</summary>
    public static Task<short> StatusAsync(RegistrationApi api, Guid userId) =>
        api.ScalarAsync<short>("SELECT status FROM wecan.users WHERE id = $1", userId);
}
