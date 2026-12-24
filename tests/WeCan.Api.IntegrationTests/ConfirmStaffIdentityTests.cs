using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Staff;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.RegistrationCompletionApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ConfirmStaffIdentity: a new code before a sensitive action.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ConfirmStaffIdentityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var api = new SignInApi();
        using var manager = await ManagerAsync(api);
        api.Registration.Clock.Advance(StaffRules.ConfirmedFor);
        using (var late = await PostAsync(manager.Client, Members, Invitation(NewStaffAddress())))
        {
            await AssertProblemAsync(late, HttpStatusCode.Forbidden, "confirmation_required");
        }

        using var confirmed = await ConfirmAsync(manager.Client, Code(api, manager.Secret));
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Equal(api.Registration.Clock.GetUtcNow() + StaffRules.ConfirmedFor,
            (await RegistrationApi.ReadObjectAsync(confirmed))["confirmedUntil"]!.GetValue<DateTimeOffset>());
        using var invited = await PostAsync(manager.Client, Members, Invitation(NewStaffAddress()));
        Assert.Equal(HttpStatusCode.Created, invited.StatusCode);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var api = new SignInApi();
        await AssertStaffOnlyAsync(api, client => ConfirmAsync(client, "123456"));

        // The code of the sign-in was used, so it does not confirm anything either.
        using var member = await StaffAsync(api);
        foreach (var code in new[] { Code(api, member.Secret), "", "12345", "abcdef" })
        {
            using var refused = await ConfirmAsync(member.Client, code);
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_code");
        }
    }

    [Fact]
    public async Task CodesCannotBeGuessedInAnOpenBrowserAsync()
    {
        await using var api = new SignInApi();
        using var member = await StaffAsync(api);
        for (var attempt = 0; attempt < StaffRules.ConfirmationsPerSession; attempt++)
        {
            using var wrong = await ConfirmAsync(member.Client, "000000");
            await AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "invalid_code");
        }

        api.Registration.Clock.Advance(NextCode);
        using var limited = await ConfirmAsync(member.Client, Code(api, member.Secret));
        await AssertProblemAsync(limited, HttpStatusCode.TooManyRequests, "rate_limited");
    }

    private static Task<HttpResponseMessage> ConfirmAsync(HttpClient client, string code) =>
        PostAsync(client, Confirmation, new JsonObject { ["code"] = code });
}
