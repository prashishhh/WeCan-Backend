using Microsoft.Extensions.DependencyInjection;
using WeCan.Application.Features.Moderation.StaffAlerts;
using WeCan.Domain.Features.Moderation;
using Xunit;
using static WeCan.Api.IntegrationTests.ModerationApi;
using static WeCan.Api.IntegrationTests.StaffApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>The team hears by email of urgent cases once, and managers of those that nobody looks at.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class StaffAlertTests
{
    [Fact]
    public async Task AnUrgentCaseReachesTheTeamOnceAndALateOneItsManagersAsync()
    {
        await using var people = new ConnectionsApi();
        await EmptyQueueAsync();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        using var manager = await ManagerAsync(people.Api);
        var caseId = await ReportedAsync(asha.Client, bikash.Id, "threat");

        // Three servers at once tell each person one time.
        await Task.WhenAll(RunAsync(people.Api), RunAsync(people.Api), RunAsync(people.Api));
        Assert.Equal([new StaffAlert(1, 0, 0)], AlertsTo(people.Api, staff.Email));
        Assert.Equal([new StaffAlert(1, 0, 0)], AlertsTo(people.Api, manager.Email));

        people.Api.Registration.Clock.Advance(ModerationRules.CriticalReminderAfter);
        await RunAsync(people.Api);
        await RunAsync(people.Api);
        Assert.Equal([new StaffAlert(1, 0, 0)], AlertsTo(people.Api, staff.Email));
        Assert.Equal([new StaffAlert(1, 0, 0), new StaffAlert(0, 0, 1)], AlertsTo(people.Api, manager.Email));
        await DecidedAsync(staff.Client, Dismissal(caseId), Dismiss());

        // Opening a case in time stops the reminder. An ordinary one waits for its decision, and makes no first alert.
        using var again = await people.AgainAsync(asha);
        using var chandra = await people.VisibleAsync();
        var seen = await ReportedAsync(again.Client, chandra.Id, "harassment");
        await RunAsync(people.Api);
        using (var opened = await staff.Client.GetAsync(new Uri($"{Reports}/{seen}", UriKind.Relative)))
        {
            opened.EnsureSuccessStatusCode();
        }

        using var deepa = await people.VisibleAsync();
        await ReportedAsync(again.Client, deepa.Id, "scam");
        people.Api.Registration.Clock.Advance(ModerationRules.HandledWithin - TimeSpan.FromMinutes(1));
        await RunAsync(people.Api);
        Assert.Equal(new StaffAlert(0, 1, 0), AlertsTo(people.Api, manager.Email)[^1]);
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(1));
        await RunAsync(people.Api);
        Assert.Equal(new StaffAlert(0, 0, 1), AlertsTo(people.Api, manager.Email)[^1]);
        Assert.Equal(2, AlertsTo(people.Api, staff.Email).Length);
    }

    [Fact]
    public async Task AnAlertThatCannotBeSentIsTriedAgainAndNeverGoesToThePersonItIsAboutAsync()
    {
        await using var people = new ConnectionsApi();
        await EmptyQueueAsync();
        using var asha = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        using var staff = await StaffAsync(people.Api);
        using var manager = await ManagerAsync(people.Api);
        await LinkAsync(staff, bikash.Id);
        await ReportedAsync(asha.Client, bikash.Id, "harassment");

        people.Api.Registration.Sender.Available = false;
        Assert.Equal(0, await RunAsync(people.Api));
        people.Api.Registration.Sender.Available = true;
        await RunAsync(people.Api);
        Assert.Equal([new StaffAlert(0, 1, 0)], AlertsTo(people.Api, manager.Email));
        Assert.Empty(AlertsTo(people.Api, staff.Email));
    }

    private static async Task<int> RunAsync(SignInApi api)
    {
        await using var scope = api.Registration.Host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AlertStaffHandler>().HandleAsync(CancellationToken.None);
    }

    private static StaffAlert[] AlertsTo(SignInApi api, string email) =>
        [.. api.Registration.Sender.StaffAlerts
            .Where(sent => string.Equals(sent.Email, email, StringComparison.OrdinalIgnoreCase))
            .Select(sent => sent.Alert)];
}
