using System.Text.Json.Nodes;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.DiscoveryApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetPlanAllowance: a person learns before the form what they can still plan and what staff will check.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetPlanAllowanceTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var clock = people.Api.Registration.Clock;

        var start = clock.GetUtcNow();
        Assert.Equal((5, null, 3, null, true), Read(await AllowedAsync(asha.Client)));
        await ActivitiesApi.DraftedAsync(people, asha.Client);
        var dropped = await EventsApi.DraftedAsync(people, asha.Client);
        await DoneAsync(EventsApi.ActAsync(asha.Client, dropped, "cancel"));
        clock.Advance(TimeSpan.FromMinutes(1));
        for (var more = 0; more < 4; more++)
        {
            await ActivitiesApi.DraftedAsync(people, asha.Client);
        }

        // The next one is possible when the oldest that counts is a day old, as creating one answers as well.
        Assert.Equal((0, start.AddHours(24), 2, null, true), Read(await AllowedAsync(asha.Client)));
        Assert.Equal((5, null, 3, null, true), Read(await AllowedAsync(bikash.Client)));
        using (var refused = await ActivitiesApi.CreateAsync(asha.Client, ActivitiesApi.Plan(people)))
        {
            Assert.Equal(start.AddHours(24), clock.GetUtcNow() + refused.Headers.RetryAfter!.Delta);
        }

        clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromMinutes(1));
        using var later = await people.AgainAsync(asha);
        Assert.Equal((1, null, 3, null, true), Read(await AllowedAsync(later.Client)));
    }

    [Fact]
    public async Task OpportunitiesCountDownAsWellAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();
        var start = people.Api.Registration.Clock.GetUtcNow();
        for (var left = 3; left > 0; left--)
        {
            Assert.Equal((left, null), await LeftAsync());
            await OpportunitiesApi.DraftedAsync(asha.Client);
        }

        Assert.Equal((0, start.AddHours(24)), await LeftAsync());

        async Task<(int, DateTimeOffset?)> LeftAsync()
        {
            var own = (await AllowedAsync(asha.Client))["opportunities"]!;
            return (own["left"]!.GetValue<int>(), own["nextAt"]?.GetValue<DateTimeOffset>());
        }
    }

    [Fact]
    public async Task ItSaysWhatPublishingWillDoAsync()
    {
        await using var people = DiscoveryApi.People();
        using var asha = await people.VisibleAsync();

        var first = await EventsApi.DraftedAsync(people, asha.Client);
        Assert.True(await ChecksAsync());
        Assert.Equal("waiting_for_check", await EventsApi.PublishAsync(asha.Client, first));
        Assert.True(await ChecksAsync());
        Assert.True(await EventsApi.DecideAsync(people, first, approve: true));
        Assert.False(await ChecksAsync());
        var second = await EventsApi.DraftedAsync(people, asha.Client);
        Assert.Equal("published", await EventsApi.PublishAsync(asha.Client, second));

        // After staff removed one, they look at the next one again.
        await StaffApi.OwnerAsync("UPDATE wecan.events SET state = 5, closed_at = $2, removed_at = $2 WHERE id = $1", second,
            people.Api.Registration.Clock.GetUtcNow());
        Assert.True(await ChecksAsync());
        Assert.Equal("waiting_for_check",
            await EventsApi.PublishAsync(asha.Client, await EventsApi.DraftedAsync(people, asha.Client)));

        async Task<bool> ChecksAsync() =>
            (await AllowedAsync(asha.Client))["events"]!["needsCheck"]!.GetValue<bool>();
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = DiscoveryApi.People();
        await DiscoveryProfileApi.AssertClosedAsync(people.Api, AllowanceAsync, ChatApi.ChatScope);
        using var asha = await people.VisibleAsync();
        people.Switches.On.Remove(DiscoveryFeature.Events);
        var own = await AllowedAsync(asha.Client);
        Assert.Equal(5, own["activities"]!["left"]!.GetValue<int>());
        Assert.True(own.ContainsKey("events"));
        Assert.Null(own["events"]);
        people.Switches.On.Remove(DiscoveryFeature.Activities);
        own = await AllowedAsync(asha.Client);
        Assert.Null(own["activities"]);
        Assert.Equal(3, own["opportunities"]!["left"]!.GetValue<int>());
        people.Switches.On.Remove(DiscoveryFeature.Opportunities);
        await ActivitiesApi.NotFoundAsync(AllowanceAsync(asha.Client));
        people.Switches.On.Add(DiscoveryFeature.Events);
        own = await AllowedAsync(asha.Client);
        Assert.Null(own["activities"]);
        Assert.Null(own["opportunities"]);
        Assert.Equal(3, own["events"]!["left"]!.GetValue<int>());
    }

    private static (int, DateTimeOffset?, int, DateTimeOffset?, bool) Read(JsonObject own) => (
        own["activities"]!["left"]!.GetValue<int>(), own["activities"]!["nextAt"]?.GetValue<DateTimeOffset>(),
        own["events"]!["left"]!.GetValue<int>(), own["events"]!["nextAt"]?.GetValue<DateTimeOffset>(),
        own["events"]!["needsCheck"]!.GetValue<bool>());
}
