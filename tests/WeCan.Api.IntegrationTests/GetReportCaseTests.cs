using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Users;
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
    public async Task OnlyAManagerSeesTheEvidenceOfChildAbuseAndEachLookIsRecordedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        using var manager = await ManagerAsync(people.Api);
        var caseId = await ReportedAsync(asha.Client, bikash.Id, "child_abuse", note: "Look at the photo.");
        var opened = people.Api.Registration.Clock.GetUtcNow();

        var seen = await ReadAsync(staff.Client, caseId);
        Assert.True(seen["critical"]!.GetValue<bool>());
        Assert.True(seen["evidenceRestricted"]!.GetValue<bool>());
        Assert.Equal(opened.AddHours(1), seen["dueAt"]!.GetValue<DateTimeOffset>());
        Assert.Empty(seen["photos"]!.AsArray());
        var report = Assert.Single(seen["reports"]!.AsArray())!;
        Assert.Equal("child_abuse", report["reason"]!.GetValue<string>());
        Assert.Null(report["note"]);
        Assert.Null(report["copy"]);

        seen = await ReadAsync(manager.Client, caseId);
        Assert.NotEmpty(seen["photos"]!.AsArray());
        Assert.Equal("Look at the photo.", seen["reports"]![0]!["note"]!.GetValue<string>());
        foreach (var reader in new[] { staff, manager })
        {
            Assert.Equal(1, await people.Api.Registration.CountAsync("""
                SELECT count(*) FROM wecan.staff_actions
                WHERE kind = 25 AND staff_id = $1 AND case_id = $2 AND subject_user_id = $3 AND reason IS NULL
                """, reader.Id, caseId, bikash.Id));
        }
    }

    [Fact]
    public async Task AReportedPersonCannotTakeTheEvidenceAwayByLeavingAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var shown = PhotosApi.Ids(await PhotosApi.ListAsync(bikash.Client)).Single();
        var caseId = await ReportedAsync(asha.Client, bikash.Id);
        var later = await PhotosApi.UploadedAsync(bikash.Client);
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, bikash.Email);
        people.Api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);

        await SignInAgainAsync(people.Api, staff.Client, staff.Email, staff.Secret);
        var photo = Assert.Single((await ReadAsync(staff.Client, caseId))["photos"]!.AsArray())!;
        Assert.Equal(shown, photo["id"]!.GetValue<Guid>());
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.media_files WHERE id = $1", later));

        // The picture goes with the copied text, twelve months after the decision.
        await DecidedAsync(staff.Client, Dismissal(caseId), Dismiss());
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(366));
        await ModerationApi.CleanUpAsync(people.Api, "report copies");
        await ModerationApi.CleanUpAsync(people.Api, "photos");
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.media_files WHERE id = $1", shown));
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
