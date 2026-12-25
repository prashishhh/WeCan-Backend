using System.Net;
using System.Text.Json.Nodes;
using WeCan.Application.Features.Moderation.Accounts;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RequireNewName: a refused name is gone at once, and the person chooses a new one without a wait.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RequireNewNameTests
{
    private static JsonObject Refused(string name, Guid? caseId = null, string rule = "impersonation")
    {
        var body = Decision(rule, caseId);
        body["name"] = name;
        return body;
    }

    private static string Route(Guid userId) => Account(userId, "/name-requirement");

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi(scope: $"{Scope} discovery:use");
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var api = people.Api.Registration;
        // A change a moment ago normally means waiting for 14 and 30 days.
        var refused = RegistrationCompletionApi.NewUsername();
        await OkAsync(await DisplayNameAsync(bikash.Client, "Famous Person"));
        await OkAsync(await UsernameAsync(bikash.Client, refused));
        var caseId = await ReportedAsync(asha.Client, bikash.Id, "impersonation");

        await DecidedAsync(staff.Client, Route(bikash.Id), Refused("display_name", caseId));
        Assert.Equal("closed 3 0", await CaseStateAsync(caseId));
        Assert.Equal($"27 {staff.Id} 2 {Why}", await LastDecisionAsync(bikash.Id));
        await DecidedAsync(staff.Client, Route(bikash.Id), Refused("username"));
        Assert.Equal($"28 {staff.Id} 2 {Why}", await LastDecisionAsync(bikash.Id));
        await RefusedAsync(staff.Client, Route(bikash.Id), Refused("username"), HttpStatusCode.Conflict,
            "already_required");
        Assert.Equal([new ModerationNotice.NewNameRequired(NameKind.DisplayName, ReportReason.Impersonation),
            new ModerationNotice.NewNameRequired(NameKind.Username, ReportReason.Impersonation)],
            NoticesTo(people.Api, bikash.Email));

        var names = await OkAsync(await ReadAsync(bikash.Client));
        Assert.Equal(PublicNames.Placeholder, names["displayName"]!.GetValue<string>());
        Assert.StartsWith("user_", names["username"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.True(names["displayNameRequired"]!.GetValue<bool>());
        Assert.True(names["usernameRequired"]!.GetValue<bool>());
        Assert.Null(names["displayNameChangeableAt"]);
        Assert.Null(names["usernameChangeableAt"]);

        // Neither the refused name nor the placeholder is an answer, and nobody else can take the username.
        await NotAllowedAsync(DisplayNameAsync(bikash.Client, "famous person"));
        await NotAllowedAsync(DisplayNameAsync(bikash.Client, PublicNames.Placeholder));
        await NotAllowedAsync(UsernameAsync(bikash.Client, refused));
        await NotAllowedAsync(UsernameAsync(bikash.Client, names["username"]!.GetValue<string>()));
        Assert.Equal(HttpStatusCode.Conflict, await SignUpChoosesAsync(api, refused));

        await OkAsync(await DisplayNameAsync(bikash.Client, "Bikash"));
        await OkAsync(await UsernameAsync(bikash.Client, RegistrationCompletionApi.NewUsername()));
        names = await OkAsync(await ReadAsync(bikash.Client));
        Assert.False(names["displayNameRequired"]!.GetValue<bool>());
        Assert.False(names["usernameRequired"]!.GetValue<bool>());

        // From now on the usual wait counts again.
        await AssertTooSoonAsync(await DisplayNameAsync(bikash.Client, "Bik"),
            api.Clock.GetUtcNow() + NameChangeRules.DisplayNameCooldown);

        await people.DispatchAsync();
        var items = await ItemsAsync(NotificationsAsync(bikash.Client));
        Assert.Equal(2, items.Count(item => item!["type"]!.GetValue<string>() == "new_name_required"));
    }

    [Fact]
    public async Task ADeletedAccountLeavesNoRefusedNameBehindAsync()
    {
        await using var api = new SignInApi();
        using var staff = await StaffAsync(api);
        var (email, userId) = await api.RegisterAsync();
        await DecidedAsync(staff.Client, Route(userId), Refused("display_name"));
        await AccountDeletionApi.ScheduleAsync(api.Registration, email);
        api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(api.Registration);

        Assert.Equal(0, await OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.name_requirements WHERE user_id = $1", userId));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var bikash = await people.VisibleAsync();
        var before = await CurrentUsernameAsync(people.Api.Registration, bikash.Id);
        await AssertStaffOnlyAsync(people.Api, client => PostAsync(client, Route(bikash.Id), Refused("username")));

        using var staff = await StaffAsync(people.Api);
        await RefusedAsync(staff.Client, Route(bikash.Id), Refused("full_name"), HttpStatusCode.BadRequest,
            "invalid_input", "name");
        await RefusedAsync(staff.Client, Route(bikash.Id), Refused("username", rule: "self_harm"),
            HttpStatusCode.BadRequest, "invalid_input", "rule");
        await RefusedAsync(staff.Client, Route(Guid.NewGuid()), Refused("username"), HttpStatusCode.NotFound,
            "not_found");
        await LinkAsync(staff, bikash.Id);
        await RefusedAsync(staff.Client, Route(bikash.Id), Refused("username"), HttpStatusCode.Forbidden,
            "conflict_of_interest");

        Assert.Equal(before, await CurrentUsernameAsync(people.Api.Registration, bikash.Id));
        Assert.Empty(NoticesTo(people.Api, bikash.Email));
    }

    private static async Task NotAllowedAsync(Task<HttpResponseMessage> call)
    {
        using var response = await call;
        await DiscoveryProfileApi.AssertProblemAsync(response, HttpStatusCode.BadRequest, "name_not_allowed");
    }
}
