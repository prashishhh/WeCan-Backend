using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DismissReportCase: closes every report, tells the reporters, and never overlooks a new report.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DismissReportCaseTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.HiddenAsync();
        using var chandra = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var caseId = await ReportedAsync(asha.Client, chandra.Id);
        await ReportedAsync(bikash.Client, chandra.Id, "scam");
        await DecidedAsync(staff.Client, Dismissal(caseId), Dismiss(reportCount: 2));
        Assert.Equal("closed 1 0", await CaseStateAsync(caseId));
        Assert.Equal($"6 {staff.Id} 0 {Why}", await LastDecisionAsync(chandra.Id));

        // Both reporters learn that somebody looked, and the reported person learns nothing.
        await people.DispatchAsync();
        foreach (var reporter in new[] { asha, bikash })
        {
            var item = Assert.Single(await ItemsAsync(NotificationsAsync(reporter.Client)))!;
            Assert.Equal("report_reviewed", item["type"]!.GetValue<string>());
            Assert.Null(item["actor"]);
        }

        Assert.Empty(await ItemsAsync(NotificationsAsync(chandra.Client)));

        // The same person can report the record again, which opens a new case.
        Assert.NotEqual(caseId, await ReportedAsync(asha.Client, chandra.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.HiddenAsync();
        using var chandra = await people.VisibleAsync();
        var caseId = await ReportedAsync(asha.Client, chandra.Id);
        await AssertStaffOnlyAsync(people.Api, client => PostAsync(client, Dismissal(caseId), Dismiss()));

        using var staff = await StaffAsync(people.Api);
        await RefusedAsync(staff.Client, Dismissal(caseId), Dismiss(0), HttpStatusCode.BadRequest, "invalid_input",
            "reportCount");
        await RefusedAsync(staff.Client, Dismissal(caseId),
            new JsonObject { ["reportCount"] = 1, ["reason"] = " " }, HttpStatusCode.BadRequest, "invalid_input",
            "reason");
        await RefusedAsync(staff.Client, Dismissal(Guid.NewGuid()), Dismiss(), HttpStatusCode.NotFound, "not_found");

        // A report that arrived after the page was opened keeps the case open.
        await ReportedAsync(bikash.Client, chandra.Id);
        await RefusedAsync(staff.Client, Dismissal(caseId), Dismiss(1), HttpStatusCode.Conflict, "case_changed");
        Assert.Equal("open 0 2", await CaseStateAsync(caseId));

        await LinkAsync(staff, chandra.Id);
        await RefusedAsync(staff.Client, Dismissal(caseId), Dismiss(2), HttpStatusCode.NotFound, "not_found");
        using var other = await StaffAsync(people.Api);
        // Another member of the team is still a colleague, so only a manager decides.
        await RefusedAsync(other.Client, Dismissal(caseId), Dismiss(2), HttpStatusCode.NotFound, "not_found");
        using var manager = await ManagerAsync(people.Api);
        await DecidedAsync(manager.Client, Dismissal(caseId), Dismiss(2));
        await RefusedAsync(manager.Client, Dismissal(caseId), Dismiss(2), HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task ReportsThatArriveDuringTheDecisionAreNeverLostAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var chandra = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var reporters = new List<Member>();
        for (var index = 0; index < 4; index++)
        {
            reporters.Add(await people.HiddenAsync());
        }

        var caseId = await ReportedAsync(asha.Client, chandra.Id);
        var decision = PostAsync(staff.Client, Dismissal(caseId), Dismiss(1));
        var reports = reporters.Select(reporter => ReportedAsync(reporter.Client, chandra.Id)).ToList();
        using var decided = await decision;
        var cases = await Task.WhenAll(reports);

        // Every report is either in the still open case or in one new open case.
        Assert.Equal(4 + (decided.StatusCode == HttpStatusCode.NoContent ? 0 : 1), await OwnerScalarAsync<long>("""
            SELECT count(*) FROM wecan.reports r JOIN wecan.report_cases c ON c.id = r.case_id
            WHERE r.subject_id = $1 AND r.status = 1 AND c.closed_at IS NULL
            """, chandra.Id));
        Assert.Single(cases.Distinct());
        reporters.ForEach(reporter => reporter.Dispose());
    }
}
