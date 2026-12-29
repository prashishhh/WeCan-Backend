using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>UpdateActivity: the host changes a coming activity, and its members hear about time and place.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class UpdateActivityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(UpdateAsync(asha.Client, id, Plan(people, ("title", "Evening walk"))));
        Assert.Equal("Evening walk", (await OpenedAsync(bikash.Client, id))["card"]!["title"]!.GetValue<string>());
        Assert.Empty(await ToldAsync(people, bikash.Client, id));

        await DoneAsync(UpdateAsync(asha.Client, id, Plan(people, ("meetingPlace", "The south gate"))));
        Assert.Equal(["activity_changed"], await ToldAsync(people, bikash.Client, id));
        Assert.Empty(await ToldAsync(people, asha.Client, id));
        Assert.Equal("place", await ChangesAsync(people, bikash.Client, id, "activity_changed"));

        // A second change replaces the notification and keeps what was not read yet, and moves the reminder and the end of the chat.
        var start = people.Api.Registration.Clock.GetUtcNow().AddDays(10);
        await DoneAsync(UpdateAsync(asha.Client, id, Plan(people, ("startsAt", start), ("endsAt", start.AddDays(1)))));
        Assert.Equal(["activity_changed"], await ToldAsync(people, bikash.Client, id));
        Assert.Equal("time,place", await ChangesAsync(people, bikash.Client, id, "activity_changed"));
        Assert.Equal(start.AddDays(-1).UtcDateTime, await people.Api.Registration.ScalarAsync<DateTime>(
            "SELECT reminder_at FROM wecan.activities WHERE id = $1", id));
        var chat = await ChatApi.ChatAsync(bikash.Client, await ChatOfAsync(bikash.Client, id));
        Assert.Equal(start.AddDays(8), chat["closesAt"]!.GetValue<DateTimeOffset>());

        // What was read is not told again.
        using (var read = await bikash.Client.PutAsJsonAsync(new Uri("/api/v1/notifications/read", UriKind.Relative),
                   new { until = people.Api.Registration.Clock.GetUtcNow() }))
        {
            Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);
        }

        await DoneAsync(UpdateAsync(asha.Client, id, Plan(people, ("startsAt", start), ("endsAt", start.AddDays(2)))));
        Assert.Equal("time", await ChangesAsync(people, bikash.Client, id, "activity_changed"));
    }

    [Fact]
    public async Task WhatHasStartedOrEndedStaysAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var cancelled = await DraftedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(ActAsync(asha.Client, cancelled, "cancel"));
        await ConflictAsync(UpdateAsync(asha.Client, cancelled, Plan(people)), "activity_closed");
        using var chandra = await people.VisibleAsync();
        await JoinedAsync(chandra.Client, id);
        await ConflictAsync(UpdateAsync(asha.Client, id, Plan(people, ("capacity", 2))), "capacity_below_members");
        await RefusedAsync(UpdateAsync(asha.Client, id, Plan(people, ("category", "no-such-thing"))),
            HttpStatusCode.BadRequest, "invalid_input");
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2));
        using var again = await people.AgainAsync(asha);
        await ConflictAsync(UpdateAsync(again.Client, id, Plan(people)), "already_started");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => UpdateAsync(client, Guid.NewGuid(), Plan(people)));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        await NotFoundAsync(UpdateAsync(bikash.Client, id, Plan(people)));
    }
}
