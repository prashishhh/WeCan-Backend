using System.Net;
using WeCan.Domain.Features.Discovery;
using WeCan.Domain.Features.People;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SwipingApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ChoosePerson: what a swipe does, what it never tells, and when two people are connected.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ChoosePersonTests
{
    private const string Alerts = "SELECT count(*) FROM wecan.notifications WHERE user_id = $1";

    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = SwipingApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        // A wish is kept to oneself: no notification, no request, and the same card as before.
        await SavedAsync(asha.Client, bikash.Id);
        await SavedAsync(asha.Client, bikash.Id);
        await people.DispatchAsync();
        Assert.Equal(0, await StaffApi.OwnerScalarAsync<long>(Alerts, bikash.Id));
        Assert.Empty(await ItemsAsync(RequestsAsync(bikash.Client)));
        Assert.Equal("none", (await PeopleApi.ProfileAsync(bikash.Client, asha.Id))["person"]!["contact"]!["state"]!
            .GetValue<string>());

        // Both want it: they are connected, the chat is open to both, and only the one who waited is told.
        var answer = await ChosenAsync(bikash.Client, asha.Id);
        Assert.Equal("connected", answer["state"]!.GetValue<string>());
        var connection = answer["connectionId"]!.GetValue<Guid>();
        var chat = answer["conversationId"]!.GetValue<Guid>();
        foreach (var (person, other) in new[] { (asha, bikash), (bikash, asha) })
        {
            var item = Assert.Single(await ItemsAsync(ListAsync(person.Client)))!;
            Assert.Equal(connection, item["connectionId"]!.GetValue<Guid>());
            Assert.Equal(chat, item["conversationId"]!.GetValue<Guid>());
            Assert.Equal(other.Id, item["person"]!["userId"]!.GetValue<Guid>());
            await ChatApi.WrittenAsync(person.Client, chat, "Namaste!");
        }

        await people.DispatchAsync();
        var told = Assert.Single(await ItemsAsync(NotificationsAsync(asha.Client)),
            item => item!["type"]!.GetValue<string>() != "message_received")!;
        Assert.Equal("connection_matched", told["type"]!.GetValue<string>());
        Assert.Equal(connection, told["subjectId"]!.GetValue<Guid>());
        Assert.DoesNotContain(await ItemsAsync(NotificationsAsync(bikash.Client)),
            item => item!["type"]!.GetValue<string>() == "connection_matched");

        // Nothing of the choices is left, so they cannot connect the two again after one of them ends it.
        Assert.Equal(0, await KeptAsync(people, asha, bikash));
        await RefusedAsync(ChooseAsync(asha.Client, bikash.Id, "connect"), HttpStatusCode.Conflict,
            "already_connected");
        using var removed = await RemoveAsync(bikash.Client, connection);
        await SavedAsync(asha.Client, bikash.Id);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = SwipingApi.People();
        await AssertClosedAsync(people.Api, client => ChooseAsync(client, Guid.NewGuid(), "connect"));
        using var asha = await people.VisibleAsync();
        using var hidden = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();
        foreach (var choice in new[] { "like", "Connect", "", null })
        {
            await RefusedAsync(ChooseAsync(asha.Client, bikash.Id, choice), HttpStatusCode.BadRequest,
                "invalid_input");
        }

        await RefusedAsync(ChooseAsync(asha.Client, asha.Id, "connect"), HttpStatusCode.BadRequest, "invalid_input");

        // Whoever wants to be found by others shows themselves first (C13). Putting a card aside needs nothing.
        await RefusedAsync(ChooseAsync(hidden.Client, bikash.Id, "connect"), HttpStatusCode.Conflict,
            "profile_hidden");
        await SavedAsync(hidden.Client, bikash.Id, "not_now");

        // Unknown, hidden, suspended and blocked people cannot be told apart, with either choice.
        using var suspended = await people.VisibleAsync();
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", suspended.Id);
        using var blocker = await people.VisibleAsync();
        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(blocker.Client, asha.Id));
        foreach (var other in new[] { Guid.NewGuid(), hidden.Id, suspended.Id, blocker.Id })
        {
            await RefusedAsync(ChooseAsync(asha.Client, other, "connect"), HttpStatusCode.NotFound, "not_found");
            await RefusedAsync(ChooseAsync(asha.Client, other, "not_now"), HttpStatusCode.NotFound, "not_found");
        }

        foreach (var feature in new[] { DiscoveryFeature.Swiping, DiscoveryFeature.People })
        {
            people.Switches.On.Remove(feature);
            await RefusedAsync(ChooseAsync(asha.Client, bikash.Id, "connect"), HttpStatusCode.NotFound, "not_found");
            people.Switches.On.Add(feature);
        }

        Assert.Equal(0, await StaffApi.OwnerScalarAsync<long>(
            "SELECT count(*) FROM wecan.people_choices WHERE user_id = $1", asha.Id));
    }

    [Fact]
    public async Task TwoPeopleWhoSwipeAtOnceGetOneConnectionAsync()
    {
        await using var people = SwipingApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var answers = await Task.WhenAll(ChooseAsync(asha.Client, bikash.Id, "connect"),
            ChooseAsync(bikash.Client, asha.Id, "connect"));
        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.StatusCode));
        var states = await Task.WhenAll(answers.Select(RegistrationApi.ReadObjectAsync));
        Assert.Equal(["connected", "saved"], states.Select(state => state["state"]!.GetValue<string>()).Order());
        Assert.Single(await ItemsAsync(ListAsync(asha.Client)));
        Assert.Equal(0, await KeptAsync(people, asha, bikash));
        Array.ForEach(answers, answer => answer.Dispose());
    }

    [Fact]
    public async Task AWishEndsWithItsTimeOrANewChoiceAsync()
    {
        await using var people = SwipingApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        // Asha thinks again, and Bikash learns nothing of it.
        await SavedAsync(asha.Client, bikash.Id);
        await SavedAsync(asha.Client, bikash.Id, "not_now");
        await SavedAsync(bikash.Client, asha.Id);

        // The wish of Bikash runs out before Asha chooses again, although no cleanup ran.
        people.Api.Registration.Clock.Advance(PersonChoiceRules.ConnectFor);
        using var later = await people.AgainAsync(asha);
        await SavedAsync(later.Client, bikash.Id);
        Assert.Empty(await ItemsAsync(ListAsync(later.Client)));
    }

    [Fact]
    public async Task ABlockAndHidingStopAMatchAsync()
    {
        await using var people = SwipingApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        await SavedAsync(asha.Client, bikash.Id);

        // Asha hides: the wish waits, and nobody can answer somebody who is hidden.
        using var hidden = await VisibilityAsync(asha.Client, visible: false);
        await AccountNamesApi.OkAsync(hidden);
        await RefusedAsync(ChooseAsync(bikash.Client, asha.Id, "connect"), HttpStatusCode.NotFound, "not_found");

        // A block removes it for good, also after it is lifted.
        await AppearAsync(asha.Client);
        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(asha.Client, bikash.Id));
        Assert.Equal(0, await KeptAsync(people, asha, bikash));
        await SafetyApi.DoneAsync(SafetyApi.UnblockAsync(asha.Client, bikash.Id));
        await SavedAsync(bikash.Client, asha.Id);
    }

    [Fact]
    public async Task ARequestIsAnsweredAndNotSwipedAsync()
    {
        await using var people = SwipingApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        await SavedAsync(bikash.Client, asha.Id);
        var request = await SentAsync(asha.Client, bikash.Id);
        foreach (var (person, other, direction) in new[] { (asha, bikash, "sent"), (bikash, asha, "received") })
        {
            using var refused = await ChooseAsync(person.Client, other.Id, "connect");
            var waiting = await AssertProblemAsync(refused, HttpStatusCode.Conflict, "request_already_waiting");
            Assert.Equal(request, waiting["requestId"]!.GetValue<Guid>());
            Assert.Equal(direction, waiting["direction"]!.GetValue<string>());
        }

        // Declining settles the older wish of Bikash too. Otherwise a swipe of Asha would connect the two against it.
        await ClosedAsync(bikash.Client, request, "decline");
        await SavedAsync(asha.Client, bikash.Id);
        Assert.Empty(await ItemsAsync(ListAsync(asha.Client)));
    }

    [Fact]
    public async Task AMatchReplacesAnExpiredRequestAndUsesNoPlaceOfTheDayAsync()
    {
        await using var people = SwipingApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var request = await SentAsync(asha.Client, bikash.Id);
        people.Api.Registration.Clock.Advance(Domain.Features.Connections.ConnectionRules.Lifetime);
        using var one = await people.AgainAsync(asha);
        using var two = await people.AgainAsync(bikash);
        await SavedAsync(one.Client, bikash.Id);
        var connection = (await ChosenAsync(two.Client, asha.Id))["connectionId"]!.GetValue<Guid>();
        Assert.Equal(5, await people.StatusAsync(request));

        // Asha chose first, but asked nobody today: a request to the same person is still possible.
        using var removed = await RemoveAsync(two.Client, connection);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        await SentAsync(one.Client, bikash.Id);
    }

    [Fact]
    public async Task TheDayHasALimitThatUndoDoesNotLiftAsync()
    {
        await using var people = SwipingApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        for (var i = 0; i < PersonChoiceRules.ConnectsPerWindow; i++)
        {
            await SavedAsync(asha.Client, bikash.Id);
            using var undone = await UndoAsync(asha.Client, bikash.Id);
            Assert.Equal(HttpStatusCode.NoContent, undone.StatusCode);
            people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(2));
        }

        using var refused = await ChooseAsync(asha.Client, bikash.Id, "connect");
        await AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.True(refused.Headers.RetryAfter!.Delta > TimeSpan.FromHours(23));

        // Putting cards aside goes on.
        await SavedAsync(asha.Client, bikash.Id, "not_now");
    }
}
