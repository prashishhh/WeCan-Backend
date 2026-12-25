using System.Net;
using System.Text.Json.Nodes;
using Xunit;
using static WeCan.Api.IntegrationTests.AccountNamesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RemoveReportedContent: each kind of record disappears for everyone, and its author learns the rule.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemoveReportedContentTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var caseId = await ReportedAsync(asha.Client, bikash.Id);
        await DecidedAsync(staff.Client, Removal(caseId), Decision("objectionable_content"));
        Assert.Equal("closed 2 0", await CaseStateAsync(caseId));
        Assert.Equal($"7 {staff.Id} 5 {Why}", await LastDecisionAsync(bikash.Id));
        Assert.False(await IsVisibleAsync(people.Api.Registration, bikash.Id));
        using (var profile = await DiscoveryProfileApi.ReadAsync(bikash.Client))
        {
            Assert.Null((await OkAsync(profile))["bio"]);
        }

        // The person opens the notice from the notification. It names the rule and never the reporter or the reason.
        await people.DispatchAsync();
        var item = Assert.Single(await ItemsAsync(NotificationsAsync(bikash.Client)))!;
        Assert.Equal("content_removed", item["type"]!.GetValue<string>());
        using var response = await GetAsync(bikash.Client, $"{Notices}/{item["subjectId"]}");
        var notice = await OkAsync(response);
        Assert.Equal("content_removed", notice["type"]!.GetValue<string>());
        Assert.Equal("objectionable_content", notice["rule"]!.GetValue<string>());
        Assert.Equal("profile", notice["removedType"]!.GetValue<string>());
        Assert.Equal(5, notice.Count);

        // With a new bio the person can appear again.
        await AppearAsync(bikash.Client);
    }

    [Fact]
    public async Task AMessageAndAnIntroductionLoseTheirTextAsync()
    {
        await using var people = ChatApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        var chat = await ChatApi.OpenAsync(asha, bikash);
        await ChatApi.WrittenAsync(bikash.Client, chat, "A fine message");
        var bad = (await ChatApi.WrittenAsync(bikash.Client, chat, "A bad message"))["messageId"]!.GetValue<Guid>();
        var message = await ReportedAsync(asha.Client, bad, targetType: "message");
        await DecidedAsync(staff.Client, Removal(message), Decision());
        Assert.Equal(["A fine message", null], await ChatApi.TextsAsync(asha.Client, chat));
        // Staff still read the copy.
        using (var kept = await GetAsync(staff.Client, $"{Reports}/{message}"))
        {
            Assert.Equal("A bad message",
                (await OkAsync(kept))["reports"]![0]!["copy"]!["text"]!.GetValue<string>());
        }

        var request = await SentAsync(chandra.Client, asha.Id, "An unkind introduction");
        var introduction = await ReportedAsync(asha.Client, request, targetType: "connection_request");
        await DecidedAsync(staff.Client, Removal(introduction), Decision());
        var received = Assert.Single(await ItemsAsync(RequestsAsync(asha.Client)))!;
        Assert.Equal(request, received["requestId"]!.GetValue<Guid>());
        Assert.Null(received["introduction"]);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        var caseId = await ReportedAsync(asha.Client, bikash.Id);
        await AssertStaffOnlyAsync(people.Api, client => PostAsync(client, Removal(caseId), Decision()));

        using var staff = await StaffAsync(people.Api);
        foreach (var rule in new[] { "", "Harassment", "incorrect_place_data" })
        {
            await RefusedAsync(staff.Client, Removal(caseId), Decision(rule), HttpStatusCode.BadRequest,
                "invalid_input", "rule");
        }

        await RefusedAsync(staff.Client, Removal(caseId), Decision(reason: ""), HttpStatusCode.BadRequest,
            "invalid_input", "reason");
        await LinkAsync(staff, bikash.Id);
        await RefusedAsync(staff.Client, Removal(caseId), Decision(), HttpStatusCode.NotFound, "not_found");
        Assert.True(await IsVisibleAsync(people.Api.Registration, bikash.Id));
        Assert.Equal("open 0 1", await CaseStateAsync(caseId));
    }
}
