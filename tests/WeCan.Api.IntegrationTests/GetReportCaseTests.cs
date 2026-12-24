using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetReportCase: the reports with their copies, kept for twelve months after the decision.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetReportCaseTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var caseId = await ReportedAsync(asha.Client, bikash.Id, note: "He wrote this to me too.");
        using (var edited = await SaveAsync(bikash.Client, Answers(("bio", "Something else entirely now."))))
        {
            await OkAsync(edited);
        }

        var found = await ReadAsync(staff.Client, caseId);
        Assert.Equal("profile", found["targetType"]!.GetValue<string>());
        Assert.Equal(bikash.Id, found["person"]!["userId"]!.GetValue<Guid>());
        Assert.Equal("active", found["person"]!["status"]!.GetValue<string>());
        Assert.True(found["urgent"]!.GetValue<bool>());
        Assert.Null(found["closedAt"]);
        Assert.Equal(1, found["reportCount"]!.GetValue<int>());
        var report = Assert.Single(found["reports"]!.AsArray())!;
        Assert.Equal(asha.Id, report["reporterId"]!.GetValue<Guid>());
        Assert.Equal("harassment", report["reason"]!.GetValue<string>());
        Assert.Equal("He wrote this to me too.", report["note"]!.GetValue<string>());
        Assert.Equal(Bio, report["copy"]!["bio"]!.GetValue<string>());
        Assert.Null(report["copy"]!["text"]);

        // The case stays readable after the decision. The note and the copy go after twelve months.
        await DecidedAsync(staff.Client, Dismissal(caseId), Dismiss());
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(364));
        await ModerationApi.CleanUpAsync(people.Api, "report copies");
        await SignInAgainAsync(people.Api, staff.Client, staff.Email, staff.Secret);
        found = await ReadAsync(staff.Client, caseId);
        Assert.Equal("no_action", found["outcome"]!.GetValue<string>());
        Assert.NotNull(found["reports"]![0]!["copy"]);
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2));
        await ModerationApi.CleanUpAsync(people.Api, "report copies");
        await SignInAgainAsync(people.Api, staff.Client, staff.Email, staff.Secret);
        report = (await ReadAsync(staff.Client, caseId))["reports"]![0]!;
        Assert.Null(report["copy"]);
        Assert.Null(report["note"]);
        Assert.Equal("harassment", report["reason"]!.GetValue<string>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        var caseId = await ReportedAsync(asha.Client, bikash.Id);
        await AssertStaffOnlyAsync(people.Api, client => GetAsync(client, $"{Reports}/{caseId}"));

        // A case about the caller looks like one that does not exist.
        using var staff = await ManagerAsync(people.Api);
        await LinkAsync(staff, bikash.Id);
        foreach (var id in new[] { caseId, Guid.NewGuid() })
        {
            using var missing = await GetAsync(staff.Client, $"{Reports}/{id}");
            await AssertProblemAsync(missing, HttpStatusCode.NotFound, "not_found");
        }
    }

    private static async Task<JsonObject> ReadAsync(HttpClient client, Guid caseId)
    {
        using var response = await GetAsync(client, $"{Reports}/{caseId}");
        return await OkAsync(response);
    }
}
