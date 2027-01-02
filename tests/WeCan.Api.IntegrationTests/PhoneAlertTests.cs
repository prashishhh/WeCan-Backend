using WeCan.Application.Features.Notifications.PhoneAlerts;
using WeCan.Domain.Features.Notifications;
using Xunit;
using static WeCan.Api.IntegrationTests.ChatApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.PhonesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>From a notification to the push service: what is sent, to whom, how often and when not (decision C24).</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class PhoneAlertTests
{
    private const string Secret = "Meet me at the blue gate at six.";

    /// <summary>Two connected people with nothing left to send. The second one has a phone.</summary>
    private static async Task<(Member Asha, Member Bikash, Guid Chat)> ChattingAsync(ConnectionsApi people)
    {
        var asha = await people.VisibleAsync();
        var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        await people.DispatchAsync();
        await people.SendAlertsAsync();
        await PhoneAsync(bikash.Client, "bikash-phone");
        return (asha, bikash, chat);
    }

    [Fact]
    public async Task AnAlertNamesNobodyAndRepeatsNothingAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        var (asha, bikash, chat) = await ChattingAsync(people);
        using var one = asha;
        using var other = bikash;
        await PhoneAsync(bikash.Client, "bikash-tablet", "ne");
        await PhoneAsync(asha.Client, "asha-phone");
        await WrittenAsync(asha.Client, chat, Secret);
        await people.DispatchAsync();
        Assert.Equal(2, await people.SendAlertsAsync());

        var english = Assert.Single(push.Received, alert => alert.RegistrationId == "bikash-phone");
        var nepali = Assert.Single(push.Received, alert => alert.RegistrationId == "bikash-tablet");
        Assert.Equal(2, push.Received.Count);
        Assert.Equal(AlertTexts.For(NotificationKind.MessageReceived, AlertLanguage.English), english.Text);
        Assert.Equal(AlertTexts.For(NotificationKind.MessageReceived, AlertLanguage.Nepali), nepali.Text);
        Assert.Equal(("message_received", "messages", chat), (english.Type, english.Group, english.SubjectId));
        var listed = Assert.Single(await ItemsAsync(NotificationsAsync(bikash.Client)),
            item => item!["type"]!.GetValue<string>() == "message_received");
        Assert.Equal(listed!["notificationId"]!.GetValue<Guid>(), english.NotificationId);

        // It was settled, and one alert stands for the chat until it is read.
        await WrittenAsync(asha.Client, chat, "Are you there?");
        await people.DispatchAsync();
        Assert.Equal(0, await people.SendAlertsAsync());
        Assert.Equal(0, await people.WaitingAsync());
    }

    [Fact]
    public async Task ReadOrTakenBackIsNeverSentAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        var (asha, bikash, chat) = await ChattingAsync(people);
        using var one = asha;
        using var other = bikash;
        var message = await WrittenAsync(asha.Client, chat, Secret);
        await people.DispatchAsync();
        Assert.Equal(1, await people.WaitingAsync());
        await DoneAsync(ReadToAsync(bikash.Client, chat, message["sequence"]!.GetValue<long>()));
        await people.DispatchAsync();
        Assert.Equal(0, await people.WaitingAsync());

        // Reading the notification itself is enough as well.
        await WrittenAsync(asha.Client, chat, Secret);
        await people.DispatchAsync();
        var id = (await ItemsAsync(NotificationsAsync(bikash.Client)))[0]!["notificationId"]!.GetValue<Guid>();
        await DoneAsync(bikash.Client.PutAsync(new Uri($"{Notifications}/{id}/read", UriKind.Relative), content: null));
        Assert.Equal(0, await people.SendAlertsAsync());
        Assert.Empty(push.Received);
        Assert.Equal(0, await people.WaitingAsync());
    }

    [Fact]
    public async Task AGroupThatIsSwitchedOffStaysInTheAppAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        var (asha, bikash, chat) = await ChattingAsync(people);
        using var one = asha;
        using var other = bikash;
        await WrittenAsync(asha.Client, chat, Secret);
        await people.DispatchAsync();

        // Switching off also counts for what already waits.
        await DoneAsync(PhonesApi.SaveAsync(bikash.Client, AllBut("messages")));
        Assert.Equal(0, await people.SendAlertsAsync());
        Assert.Contains(await ItemsAsync(NotificationsAsync(bikash.Client)),
            item => item!["type"]!.GetValue<string>() == "message_received");

        using var chandra = await people.VisibleAsync();
        await SentAsync(chandra.Client, bikash.Id);
        await people.DispatchAsync();
        Assert.Equal(1, await people.SendAlertsAsync());
        Assert.Equal("connection_requested", Assert.Single(push.Received).Type);
    }

    [Theory]
    [InlineData("UPDATE wecan.user_sessions SET revoked_at = greatest(now(), created_at) WHERE user_id = $1")]
    [InlineData("""
        UPDATE wecan.user_sessions
        SET created_at = created_at - interval '31 days', last_seen_at = created_at - interval '31 days'
        WHERE user_id = $1
        """)]
    [InlineData("DELETE FROM wecan.user_sessions WHERE user_id = $1")]
    [InlineData("UPDATE wecan.users SET status = 2 WHERE id = $1")]
    public async Task APhoneThatIsSignedOutGetsNothingAsync(string ending)
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        var (asha, bikash, chat) = await ChattingAsync(people);
        using var one = asha;
        using var other = bikash;
        await WrittenAsync(asha.Client, chat, Secret);
        await people.DispatchAsync();
        await people.Api.Registration.ExecuteAsync(ending, bikash.Id);
        Assert.Equal(0, await people.SendAlertsAsync());
        Assert.Empty(push.Received);
        Assert.Equal(0, await people.WaitingAsync());
    }

    [Fact]
    public async Task NothingArrivesFromABlockedPersonAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        var (asha, bikash, chat) = await ChattingAsync(people);
        using var one = asha;
        using var other = bikash;
        await WrittenAsync(asha.Client, chat, Secret);
        await people.DispatchAsync();
        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        Assert.Equal(0, await people.SendAlertsAsync());
        Assert.Empty(push.Received);
    }

    [Fact]
    public async Task ThePersonBeforeGetsNothingOnASharedPhoneAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        var (asha, bikash, chat) = await ChattingAsync(people);
        using var one = asha;
        using var other = bikash;
        await WrittenAsync(asha.Client, chat, Secret);
        await people.DispatchAsync();
        using var chandra = await people.HiddenAsync();
        await PhoneAsync(chandra.Client, "bikash-phone");
        Assert.Equal(0, await people.SendAlertsAsync());
        Assert.Empty(push.Received);
    }

    [Fact]
    public async Task APhoneWithoutTheAppIsForgottenAsync()
    {
        var push = new PushService { Answer = _ => new AlertDelivery(AlertOutcome.PhoneGone) };
        await using var people = PhonesApi.People(push);
        var (asha, bikash, chat) = await ChattingAsync(people);
        using var one = asha;
        using var other = bikash;
        await WrittenAsync(asha.Client, chat, Secret);
        await people.DispatchAsync();
        Assert.Equal(0, await people.SendAlertsAsync());
        Assert.Equal(0, await people.PhonesOfAsync(bikash.Id));
        Assert.Equal(0, await people.WaitingAsync());
    }

    [Fact]
    public async Task AFailureIsTriedAgainForAnHourAsync()
    {
        var push = new PushService { Answer = _ => new AlertDelivery(AlertOutcome.Unavailable) };
        await using var people = PhonesApi.People(push);
        var (asha, bikash, chat) = await ChattingAsync(people);
        using var one = asha;
        using var other = bikash;
        await WrittenAsync(asha.Client, chat, Secret);
        await people.DispatchAsync();
        await people.SendAlertsAsync();
        await people.SendAlertsAsync();
        Assert.Single(push.Received);

        // The second attempt comes after a minute and a few seconds, and the third after two more.
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(76));
        await people.SendAlertsAsync();
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(76));
        await people.SendAlertsAsync();
        Assert.Equal(2, push.Received.Count);
        Assert.Equal(1, await people.WaitingAsync());

        push.Answer = _ => new AlertDelivery(AlertOutcome.Sent);
        people.Api.Registration.Clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(1, await people.SendAlertsAsync());
        Assert.Equal(0, await people.WaitingAsync());

        using var chandra = await people.VisibleAsync();
        await SentAsync(chandra.Client, bikash.Id);
        await people.DispatchAsync();
        people.Api.Registration.Clock.Advance(AlertRules.TriedFor);
        Assert.Equal(0, await people.SendAlertsAsync());
        Assert.Equal(0, await people.WaitingAsync());
    }

    [Fact]
    public async Task ServersSendEachAlertOnceAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        using var bikash = await people.VisibleAsync();
        for (var number = 0; number < 8; number++)
        {
            await PhoneAsync(bikash.Client, $"phone-{number}");
        }

        for (var number = 0; number < 4; number++)
        {
            using var other = await people.VisibleAsync();
            await SentAsync(other.Client, bikash.Id);
        }

        await people.DispatchAsync();
        Assert.Equal(32, await people.WaitingAsync());
        var sent = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => people.SendAlertsAsync()));
        Assert.Equal(32, sent.Sum());
        Assert.Equal(32, push.Received.DistinctBy(alert => (alert.RegistrationId, alert.NotificationId)).Count());
        Assert.Equal(0, await people.WaitingAsync());
    }

    [Fact]
    public async Task NothingIsPreparedWithoutAPushServiceAsync()
    {
        await using var people = PhonesApi.People(new PushService(isAvailable: false));
        var (asha, bikash, chat) = await ChattingAsync(people);
        using var one = asha;
        using var other = bikash;
        await WrittenAsync(asha.Client, chat, Secret);
        await people.DispatchAsync();
        Assert.Equal(0, await people.WaitingAsync());
        Assert.Contains(await ItemsAsync(NotificationsAsync(bikash.Client)),
            item => item!["type"]!.GetValue<string>() == "message_received");
    }

    [Fact]
    public async Task WhatStaffDecidedStaysInTheAppAsync()
    {
        var push = new PushService();
        await using var people = PhonesApi.People(push);
        using var asha = await people.HiddenAsync();
        await PhoneAsync(asha.Client, "asha-phone");
        // Days old by the clock of the host, so no later test sends them.
        await people.Api.Registration.ExecuteAsync("""
            INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, created_at)
            SELECT kind, $1, gen_random_uuid(), $2 FROM generate_series(1, 59) kind
            """, asha.Id, people.Api.Registration.Clock.GetUtcNow().AddDays(-3));
        await people.DispatchAsync();
        var reaching = Enum.GetValues<NotificationKind>().Where(kind => AlertRules.Group(kind) is not null).ToArray();
        Assert.Equal(reaching.Length, await people.WaitingAsync());
        Assert.Equal(reaching.Order().Select(kind => (short)kind), await KindsAsync(people));
    }

    private static async Task<IEnumerable<short>> KindsAsync(ConnectionsApi people) =>
        (await people.Api.Registration.ScalarAsync<short[]>("""
            SELECT array_agg(n.kind ORDER BY n.kind) FROM wecan.phone_alerts a
            JOIN wecan.notifications n ON n.id = a.notification_id
            """))!;

    [Fact]
    public async Task ADeletedAccountLeavesNoPhoneAsync()
    {
        await using var people = PhonesApi.People(new PushService());
        using var asha = await people.HiddenAsync();
        await PhoneAsync(asha.Client, "asha-phone");
        await DoneAsync(PhonesApi.SaveAsync(asha.Client, AllBut("messages")));
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, asha.Email);
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(31));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);
        Assert.Equal(0, await people.PhonesOfAsync(asha.Id));
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.notification_settings WHERE user_id = $1", asha.Id));
    }
}
