using WeCan.Application.Features.Notifications.PhoneAlerts;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.Notifications;
using Xunit;
using static WeCan.Api.IntegrationTests.ChatApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.PhonesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Quiet hours: silence, one alert at the end, and the few things that come through (decision C45).</summary>
/// <remarks>Each test starts at 15:45 in Kathmandu. The hours end at 17:00, 75 minutes later.</remarks>
[Collection(RegistrationDocuments.Name)]
public sealed class QuietHoursAlertTests
{
    private static readonly TimeSpan UntilTheEnd = TimeSpan.FromMinutes(75);

    /// <summary>Bikash has two phones and quiet hours. Asha can write to them.</summary>
    private static async Task<(Member Asha, Member Bikash, Guid Chat)> QuietAsync(ConnectionsApi people)
    {
        var asha = await people.VisibleAsync();
        var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        await people.DispatchAsync();
        await people.SendAlertsAsync();
        await PhoneAsync(bikash.Client, "bikash-phone");
        await PhoneAsync(bikash.Client, "bikash-tablet", "ne");
        await DoneAsync(SaveQuietAsync(bikash.Client, Quiet()));
        return (asha, bikash, chat);
    }

    [Fact]
    public async Task ANightEndsWithOneAlertForEachPhoneAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        var (asha, bikash, chat) = await QuietAsync(people);
        using var one = asha;
        using var other = bikash;
        using var chandra = await people.VisibleAsync();
        await WrittenAsync(asha.Client, chat, "Are you awake?");
        await SentAsync(chandra.Client, bikash.Id);
        await people.DispatchAsync();
        Assert.Equal(0, await people.SendAlertsAsync());

        // The app shows everything at once.
        var listed = (await ItemsAsync(NotificationsAsync(bikash.Client)))
            .Select(item => item!["type"]!.GetValue<string>()).ToArray();
        Assert.Contains("message_received", listed);
        Assert.Contains("connection_requested", listed);

        people.Api.Registration.Clock.Advance(UntilTheEnd - TimeSpan.FromSeconds(1));
        Assert.Equal(0, await people.SendAlertsAsync());
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));

        // Two servers that wake up together still send one alert to each phone.
        var sent = await Task.WhenAll(people.SendAlertsAsync(), people.SendAlertsAsync());
        Assert.Equal(2, sent.Sum());
        Assert.Equal(["bikash-phone", "bikash-tablet"], push.Received.Select(alert => alert.RegistrationId).Order());
        Assert.All(push.Received, alert =>
        {
            Assert.Equal((AlertRules.SummaryCode, null, null), (alert.Type, alert.SubjectId, alert.NotificationId));
        });
        Assert.Equal(AlertTexts.Summary(AlertLanguage.Nepali),
            push.Received.Single(alert => alert.RegistrationId == "bikash-tablet").Text);
        Assert.Equal(0, await people.WaitingAsync());
        Assert.Equal(0, await people.SendAlertsAsync());

        // After the hours an alert goes out as always.
        using var dipa = await people.VisibleAsync();
        await SentAsync(dipa.Client, bikash.Id);
        await people.DispatchAsync();
        Assert.Equal(2, await people.SendAlertsAsync());
    }

    [Fact]
    public async Task NothingIsSaidAboutWhatWasReadSwitchedOffOrBlockedAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        var (asha, bikash, chat) = await QuietAsync(people);
        using var one = asha;
        using var other = bikash;
        using var chandra = await people.VisibleAsync();
        using var dipa = await people.VisibleAsync();
        var message = await WrittenAsync(asha.Client, chat, "Read in the app.");
        await SentAsync(chandra.Client, bikash.Id);
        await SentAsync(dipa.Client, bikash.Id);
        await people.DispatchAsync();
        Assert.Equal(0, await people.SendAlertsAsync());
        await DoneAsync(ReadToAsync(bikash.Client, chat, message["sequence"]!.GetValue<long>()));
        await DoneAsync(BlockAsync(bikash.Client, chandra.Id));
        await DoneAsync(PhonesApi.SaveAsync(bikash.Client, AllBut("requests")));
        await people.DispatchAsync();

        people.Api.Registration.Clock.Advance(UntilTheEnd);
        Assert.Equal(0, await people.SendAlertsAsync());
        Assert.Empty(push.Received);
        Assert.Equal(0, await people.WaitingAsync());
    }

    [Fact]
    public async Task OtherHoursCountAtOnceAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        var (asha, bikash, chat) = await QuietAsync(people);
        using var one = asha;
        using var other = bikash;
        await WrittenAsync(asha.Client, chat, "Hello");
        await people.DispatchAsync();
        Assert.Equal(0, await people.SendAlertsAsync());

        // Longer hours, and then the same hours in a place where they are over already.
        await DoneAsync(SaveQuietAsync(bikash.Client, Quiet(until: "18:00")));
        Assert.Equal(0, await people.SendAlertsAsync());
        await DoneAsync(SaveQuietAsync(bikash.Client, Quiet(until: "18:00", timeZone: "Asia/Tokyo")));
        Assert.Equal(2, await people.SendAlertsAsync());

        await DoneAsync(SaveQuietAsync(bikash.Client, Quiet(isOn: false, from: "00:00", until: "23:59")));
        using var chandra = await people.VisibleAsync();
        await SentAsync(chandra.Client, bikash.Id);
        await people.DispatchAsync();
        Assert.Equal(2, await people.SendAlertsAsync());
        Assert.Equal(2, push.Received.Count(alert => alert.Type == "connection_requested"));
    }

    [Fact]
    public async Task OnlyAPlanThatStartsSoonComesThroughAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        people.Switches.On.Add(DiscoveryFeature.Activities);
        var (asha, bikash, _) = await QuietAsync(people);
        using var one = asha;
        using var other = bikash;
        var now = people.Api.Registration.Clock.GetUtcNow();
        var soon = await JoinedPlanAsync(now.AddHours(12));
        var later = await JoinedPlanAsync(now.AddHours(13));
        await people.DispatchAsync();
        await people.SendAlertsAsync();
        Assert.Empty(push.Received);

        await DoneAsync(ActivitiesApi.ActAsync(asha.Client, later, "cancel"));
        await people.DispatchAsync();
        Assert.Equal(0, await people.SendAlertsAsync());
        await DoneAsync(ActivitiesApi.ActAsync(asha.Client, soon, "cancel"));
        await people.DispatchAsync();
        Assert.Equal(2, await people.SendAlertsAsync());
        Assert.All(push.Received, alert => Assert.Equal(("activity_cancelled", (Guid?)soon),
            (alert.Type, alert.SubjectId)));

        async Task<Guid> JoinedPlanAsync(DateTimeOffset start)
        {
            var id = await ActivitiesApi.PublishedAsync(people, asha.Client, ("startsAt", start),
                ("endsAt", start.AddHours(1)));
            await ActivitiesApi.JoinedAsync(bikash.Client, id);
            return id;
        }
    }

    [Fact]
    public async Task AFailedSummaryIsTriedForAnHourAndAGonePhoneIsForgottenAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        var (asha, bikash, chat) = await QuietAsync(people);
        using var one = asha;
        using var other = bikash;
        await WrittenAsync(asha.Client, chat, "Hello");
        await people.DispatchAsync();
        Assert.Equal(0, await people.SendAlertsAsync());
        push.Answer = alert => new AlertDelivery(
            alert.RegistrationId == "bikash-tablet" ? AlertOutcome.PhoneGone : AlertOutcome.Unavailable);
        people.Api.Registration.Clock.Advance(UntilTheEnd);
        for (var minutes = 1; minutes <= 64; minutes *= 2)
        {
            Assert.Equal(0, await people.SendAlertsAsync());
            people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(minutes));
        }

        Assert.Equal(1, await people.PhonesOfAsync(bikash.Id));
        Assert.Equal(AlertRules.SummaryAttempts, push.Received.Count(alert => alert.RegistrationId == "bikash-phone"));
        Assert.Equal(0, await people.WaitingAsync());
    }
}
