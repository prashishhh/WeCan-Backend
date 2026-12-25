using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Discovery.CleanUpDiscovery;
using WeCan.Application.Features.Moderation.Accounts;
using Xunit;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls of staff about reports and accounts.</summary>
internal static class ModerationApi
{
    public const string Queue = "/api/v1/staff/queue";
    public const string Reports = "/api/v1/staff/reports";
    public const string Accounts = "/api/v1/staff/accounts";
    public const string Actions = "/api/v1/staff/actions";
    public const string BannedWords = "/api/v1/staff/banned-words";
    public const string Notices = "/api/v1/account/notices";
    public const string Why = "Checked with the team";

    public static string Dismissal(Guid caseId) => $"{Reports}/{caseId}/dismissal";

    public static string Removal(Guid caseId) => $"{Reports}/{caseId}/content-removal";

    public static string Account(Guid userId, string action = "") => $"{Accounts}/{userId}{action}";

    /// <summary>An appeal in the staff API.</summary>
    public static string Appeals(Guid appealId, string action = "") => $"/api/v1/staff/appeals/{appealId}{action}";

    /// <summary>A match with a banned person in the staff API.</summary>
    public static string SignUpReviews(Guid reviewId, string action = "") =>
        $"/api/v1/staff/sign-up-reviews/{reviewId}{action}";

    public static JsonObject Dismiss(int reportCount = 1) => new() { ["reportCount"] = reportCount, ["reason"] = Why };

    /// <summary>The body of a warning, a ban or a content removal.</summary>
    public static JsonObject Decision(string rule = "harassment", Guid? caseId = null, string reason = Why)
    {
        var body = new JsonObject { ["rule"] = rule, ["reason"] = reason };
        if (caseId is { } answered)
        {
            body["caseId"] = answered;
        }

        return body;
    }

    public static JsonObject Suspension(int days = 7, string rule = "harassment", Guid? caseId = null)
    {
        var body = Decision(rule, caseId);
        body["days"] = days;
        return body;
    }

    /// <summary>Asserts a decision that answers without a body.</summary>
    public static async Task DecidedAsync(HttpClient client, string route, JsonObject body)
    {
        using var response = await PostAsync(client, route, body);
        Assert.True(response.StatusCode == HttpStatusCode.NoContent,
            $"{route} answered {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }

    public static async Task RefusedAsync(HttpClient client, string route, JsonObject body, HttpStatusCode status,
        string code, string? field = null)
    {
        using var response = await PostAsync(client, route, body);
        var problem = await DiscoveryProfileApi.AssertProblemAsync(response, status, code);
        Assert.Equal(field, problem["field"]?.GetValue<string>());
    }

    /// <summary>Reports a person and returns the case that the report belongs to.</summary>
    public static async Task<Guid> ReportedAsync(HttpClient reporter, Guid targetId, string reason = "harassment",
        string targetType = "profile", string? note = null)
    {
        using var sent = await SafetyApi.ReportAsync(reporter, targetId, reason, note, targetType);
        var report = await SafetyApi.ReportIdAsync(sent);
        return await OwnerScalarAsync<Guid>("SELECT case_id FROM wecan.reports WHERE id = $1", report);
    }

    /// <summary>Links the member of the team to their own account in the app.</summary>
    public static Task LinkAsync(Person staff, Guid userId) =>
        OwnerAsync("UPDATE wecan.staff_accounts SET app_user_id = $2 WHERE id = $1", staff.Id, userId);

    /// <summary>Closes everything that other tests left waiting for staff, so a test sees only its own.</summary>
    public static async Task EmptyQueueAsync()
    {
        await OwnerAsync("UPDATE wecan.reports SET status = 2, closed_at = created_at WHERE status = 1");
        await OwnerAsync(
            "UPDATE wecan.report_cases SET closed_at = opened_at, outcome = 1 WHERE closed_at IS NULL");
        await OwnerAsync("""
            UPDATE wecan.media_files SET state = 4, position = NULL, replaces_id = NULL, removed_at = uploaded_at
            WHERE state = 1
            """);
        await OwnerAsync("SELECT wecan.withdraw_check(target_type, target_id) FROM wecan.content_checks");
        await OwnerAsync("UPDATE wecan.appeals SET decided_at = sent_at, accepted = false WHERE decided_at IS NULL");
        await OwnerAsync("UPDATE wecan.sign_up_reviews SET decided_at = sent_at, answer = 2 WHERE decided_at IS NULL");
        await OwnerAsync("SELECT wecan.close_community(id, read_only_at) FROM wecan.communities WHERE state = 4");
    }

    /// <summary>Runs one part of the hourly tidying, as the background service does.</summary>
    public static async Task<int> CleanUpAsync(SignInApi api, string part)
    {
        await using var scope = api.Registration.Host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetServices<IDiscoveryCleanup>().Single(cleanup => cleanup.Name == part)
            .RunAsync(CancellationToken.None);
    }

    /// <summary>The state of the case as "status outcome open-reports".</summary>
    public static Task<string> CaseStateAsync(Guid caseId) => OwnerScalarAsync<string>("""
        SELECT concat_ws(' ', CASE WHEN closed_at IS NULL THEN 'open' ELSE 'closed' END, coalesce(outcome, 0),
                         (SELECT count(*) FROM wecan.reports WHERE case_id = c.id AND status = 1))
        FROM wecan.report_cases c WHERE id = $1
        """, caseId);

    /// <summary>The newest recorded decision about a person, as "kind by rule reason".</summary>
    public static Task<string> LastDecisionAsync(Guid userId) => OwnerScalarAsync<string>("""
        SELECT concat_ws(' ', kind, staff_id, coalesce(rule, 0), reason) FROM wecan.staff_actions
        WHERE subject_user_id = $1 AND kind NOT IN (25, 26) ORDER BY created_at DESC, id DESC LIMIT 1
        """, userId);

    /// <summary>What a person was told by email, in order.</summary>
    public static ModerationNotice[] NoticesTo(SignInApi api, string email) =>
        [.. api.Registration.Sender.ModerationNotices
            .Where(sent => string.Equals(sent.Email, email, StringComparison.OrdinalIgnoreCase))
            .Select(sent => sent.Notice)];
}
