using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WeCan.Api.Features.Now.KeepNowTime;
using WeCan.Domain.Features.Now;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.NowApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>The job that keeps the time of sessions, and what stays after them.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class NowTimeTests
{
    [Fact]
    public async Task ThePublisherIsToldOnceAndTheSessionClosesAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var paused = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client, ("minutes", 30));
        var hidden = await StartedAsync(paused.Client, ("minutes", 30));
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(paused.Client, hidden, "pause"));
        var invitation = await InvitedAsync(bikash.Client, id);
        var clock = people.Api.Registration.Clock;

        clock.Advance(TimeSpan.FromMinutes(20) - TimeSpan.FromSeconds(1));
        await KeepTimeAsync(people);
        using var soon = await people.AgainAsync(asha);
        Assert.DoesNotContain("now_ending", await ToldAsync(people, soon.Client));

        clock.Advance(TimeSpan.FromSeconds(1));
        await Task.WhenAll(KeepTimeAsync(people), KeepTimeAsync(people));
        Assert.Single(await ToldAsync(people, soon.Client), "now_ending");
        using var other = await people.AgainAsync(paused);
        Assert.Empty(await ToldAsync(people, other.Client));

        clock.Advance(TimeSpan.FromMinutes(10));
        var services = people.Api.Registration.Host.Services.GetRequiredService<IServiceScopeFactory>();
        using var service = new NowTimeService(services, NullLogger<NowTimeService>.Instance);
        Assert.True(await service.RunOnceAsync(CancellationToken.None));
        Assert.Equal((short)NowStatus.Expired, await SessionStatusAsync(people, id));
        Assert.Equal((short)NowStatus.Expired, await SessionStatusAsync(people, hidden));
        Assert.Equal((short)NowInvitationStatus.Expired, await InvitationStatusAsync(people, invitation));
        using var after = await people.AgainAsync(asha);
        Assert.Empty(await ToldAsync(people, after.Client));
    }

    [Fact]
    public async Task AClosedSessionIsRemovedAfterThirtyDaysAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var id = await StartedAsync(asha.Client);
        var invitation = await InvitedAsync(bikash.Client, id);
        await SafetyApi.DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        var clock = people.Api.Registration.Clock;
        clock.Advance(NowRules.KeptAfterClosing - TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "now");
        Assert.Equal((short)NowStatus.Ended, await SessionStatusAsync(people, id));
        clock.Advance(TimeSpan.FromSeconds(1));
        await ModerationApi.CleanUpAsync(people.Api, "now");
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.now_sessions WHERE id = $1", id));
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.now_invitations WHERE id = $1", invitation));
    }

    [Fact]
    public async Task ADeletedAccountLeavesNothingBehindAsync()
    {
        await using var people = NowApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var own = await StartedAsync(asha.Client);
        var others = await StartedAsync(bikash.Client);
        var sent = await InvitedAsync(asha.Client, others);
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, asha.Email);
        Assert.Equal((short)NowStatus.Ended, await SessionStatusAsync(people, own));
        Assert.Equal((short)NowInvitationStatus.Cancelled, await InvitationStatusAsync(people, sent));

        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);
        Assert.Equal(0, await people.Api.Registration.CountAsync("""
            SELECT (SELECT count(*) FROM wecan.now_sessions WHERE user_id = $1)
                   + (SELECT count(*) FROM wecan.now_invitations WHERE inviter_id = $1)
            """, asha.Id));
    }
}
