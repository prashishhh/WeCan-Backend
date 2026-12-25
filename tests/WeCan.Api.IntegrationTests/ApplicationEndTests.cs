using System.Text.Json.Nodes;
using WeCan.Domain.Features.Opportunities;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>What ends an application besides an answer.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ApplicationEndTests
{
    [Fact]
    public async Task ABlockWithdrawsItWithoutAWordAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var application = await AppliedAsync(bikash.Client, id);
        var accepted = await AppliedAsync(chandra.Client, id);
        var chat = await AcceptedAsync(asha.Client, id, accepted);
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        await DoneAsync(BlockAsync(chandra.Client, asha.Id));
        Assert.Equal(ApplicationState.Withdrawn, await ApplicationStateAsync(application));
        Assert.Empty(await ToldAsync(people, bikash.Client, id));
        Assert.Empty(await ToldAsync(people, asha.Client, id));
        Assert.Empty(await ReceivedAsync(asha.Client, id, "accepted"));
        await ChatApi.AssertReadOnlyAsync(chandra.Client, chat);
        await NotFoundAsync(AnswerAsync(asha.Client, id, application, "accept"));
    }

    [Fact]
    public async Task AClosedAccountEndsWhatWaitsAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var application = await AppliedAsync(bikash.Client, id);
        var other = await AppliedAsync(chandra.Client, id);
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, bikash.Email);
        Assert.Equal(ApplicationState.Withdrawn, await ApplicationStateAsync(application));
        Assert.Equal([other], await ReceivedAsync(asha.Client, id));
        Assert.Contains("application_received", await ToldAsync(people, asha.Client, id));
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, asha.Email);
        Assert.Equal(ApplicationState.Withdrawn, await ApplicationStateAsync(other));

        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.opportunity_applications WHERE id = ANY($1)", new[] { application, other }));
    }

    [Fact]
    public async Task OneWithoutAnAnswerGoesThirtyDaysAfterTheListingAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var waiting = await AppliedAsync(bikash.Client, id);
        var accepted = await AppliedAsync(chandra.Client, id);
        await AcceptedAsync(asha.Client, id, accepted);
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        var clock = people.Api.Registration.Clock;
        clock.Advance(OpportunityRules.LeftoversKeptFor - TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "opportunities");
        Assert.Equal(ApplicationState.Pending, await ApplicationStateAsync(waiting));
        clock.Advance(TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "opportunities");
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.opportunity_applications WHERE id = $1", waiting));
        Assert.Equal(ApplicationState.Accepted, await ApplicationStateAsync(accepted));
        using var again = await people.AgainAsync(asha);
        Assert.DoesNotContain("application_received", await ToldAsync(people, again.Client, id));
    }

    [Fact]
    public async Task StaffRemoveAReportedIntroductionAndListingAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var application = await AppliedAsync(bikash.Client, id, "Send me money first");
        var waiting = await AppliedAsync(chandra.Client, id);
        const string Kind = "opportunity_application";
        await NotFoundAsync(SafetyApi.ReportAsync(bikash.Client, application, "scam", targetType: Kind));
        await NotFoundAsync(SafetyApi.ReportAsync(chandra.Client, application, "scam", targetType: Kind));
        var report = await ModerationApi.ReportedAsync(asha.Client, application, "scam", Kind);
        using var staff = await StaffApi.StaffAsync(people.Api);
        using (var opened = await staff.Client.GetAsync(new Uri($"{ModerationApi.Reports}/{report}", UriKind.Relative)))
        {
            Assert.Contains("Send me money first", (await AccountNamesApi.OkAsync(opened)).ToJsonString());
        }

        await ModerationApi.DecidedAsync(staff.Client, ModerationApi.Removal(report),
            new JsonObject { ["rule"] = "scam", ["reason"] = "Asks for money" });
        var items = await ItemsAsync(ApplicationsAsync(asha.Client, id));
        Assert.Equal(2, items.Count);
        Assert.DoesNotContain("money", items.ToJsonString());

        // A listing that staff remove takes its waiting applications with it.
        var listing = await ModerationApi.ReportedAsync(chandra.Client, id, "scam", "opportunity");
        await ModerationApi.DecidedAsync(staff.Client, ModerationApi.Removal(listing),
            new JsonObject { ["rule"] = "scam", ["reason"] = "Asks for money" });
        Assert.Equal(ApplicationState.Withdrawn, await ApplicationStateAsync(waiting));
        await NotFoundAsync(ApplicationsAsync(asha.Client, id));
        await DoneAsync(AnswerAsync(chandra.Client, id, waiting, "withdraw"));
    }
}
