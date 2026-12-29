using System.Net;
using WeCan.Domain.Features.Connections;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SendConnectionRequest: who may ask whom, how often, and one open request per pair.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SendConnectionRequestTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var response = await SendAsync(asha.Client, bikash.Id, " Namaste! I hike too. ");
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var sent = await RegistrationApi.ReadObjectAsync(response);
        Assert.Equal(people.Api.Registration.Clock.GetUtcNow() + ConnectionRules.Lifetime,
            sent["expiresAt"]!.GetValue<DateTimeOffset>(), TimeSpan.FromMilliseconds(1));

        var received = Assert.Single(await ItemsAsync(RequestsAsync(bikash.Client)))!;
        Assert.Equal("Namaste! I hike too.", received["introduction"]!.GetValue<string>());
        Assert.Equal(asha.Id, received["person"]!["userId"]!.GetValue<Guid>());

        // Sending again and asking back both lead to the waiting request, which nobody accepted.
        using var again = await SendAsync(asha.Client, bikash.Id);
        var waiting = await AssertProblemAsync(again, HttpStatusCode.Conflict, "request_already_waiting");
        Assert.Equal("sent", waiting["direction"]!.GetValue<string>());
        using var back = await SendAsync(bikash.Client, asha.Id);
        waiting = await AssertProblemAsync(back, HttpStatusCode.Conflict, "request_already_waiting");
        Assert.Equal("received", waiting["direction"]!.GetValue<string>());
        Assert.Equal(sent["requestId"]!.GetValue<Guid>(), waiting["requestId"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task TwoPeopleWhoAskEachOtherAtOnceGetOneRequestAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var answers = await Task.WhenAll(Enumerable.Range(0, 6).Select(i =>
            i % 2 == 0 ? SendAsync(asha.Client, bikash.Id) : SendAsync(bikash.Client, asha.Id)));
        Assert.Equal(1, answers.Count(answer => answer.StatusCode == HttpStatusCode.Created));
        Assert.Equal(5, answers.Count(answer => answer.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.connections WHERE requester_id IN ($1, $2)", asha.Id, bikash.Id));
        Array.ForEach(answers, answer => answer.Dispose());
    }

    [Fact]
    public async Task ADeclineAllowsOneMoreRequestAfterThirtyDaysAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var clock = people.Api.Registration.Clock;
        await ClosedAsync(bikash.Client, await SentAsync(asha.Client, bikash.Id), "decline");

        clock.Advance(ConnectionRules.AskAgainAfter - TimeSpan.FromMinutes(1));
        await people.CleanUpAsync();
        using var early = await people.AgainAsync(asha);
        using var refused = await SendAsync(early.Client, bikash.Id);
        await AssertProblemAsync(refused, HttpStatusCode.Conflict, "request_too_soon");

        clock.Advance(TimeSpan.FromMinutes(1));
        await people.CleanUpAsync();
        using var later = await people.AgainAsync(asha);
        using var answering = await people.AgainAsync(bikash);
        await ClosedAsync(answering.Client, await SentAsync(later.Client, bikash.Id), "decline");

        // The second decline is final for the sender, who gets the answer for a person who does not exist.
        clock.Advance(TimeSpan.FromDays(80));
        await people.CleanUpAsync();
        using var last = await people.AgainAsync(asha);
        using var final = await SendAsync(last.Client, bikash.Id);
        await AssertProblemAsync(final, HttpStatusCode.NotFound, "not_found");

        // The person who declined can still ask.
        using var restarting = await people.AgainAsync(bikash);
        await SentAsync(restarting.Client, asha.Id);
    }

    [Fact]
    public async Task LimitsHoldAsync()
    {
        await using var people = new ConnectionsApi();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        for (var i = 0; i < ConnectionRules.PerPersonAndWindow; i++)
        {
            await ClosedAsync(asha.Client, await SentAsync(asha.Client, bikash.Id), "cancel");
        }

        using var again = await SendAsync(asha.Client, bikash.Id);
        await AssertProblemAsync(again, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.True(again.Headers.RetryAfter!.Delta > TimeSpan.FromHours(23));

        // Requests to others that fill the day up to one below the limit. Then two at once can use only one place.
        await people.Api.Registration.ExecuteAsync("""
            INSERT INTO wecan.connections (id, low_id, high_id, requester_id, status, created_at, expires_at, closed_at)
            SELECT gen_random_uuid(), least($1, $2), greatest($1, $2), $1, 4, $3, $3 + interval '14 days', $3
            FROM generate_series(1, $4)
            """, asha.Id, bikash.Id, people.Api.Registration.Clock.GetUtcNow(),
            ConnectionRules.PerWindow - ConnectionRules.PerPersonAndWindow - 1);
        using var chandra = await people.VisibleAsync();
        using var deepa = await people.VisibleAsync();
        var answers = await Task.WhenAll(SendAsync(asha.Client, chandra.Id), SendAsync(asha.Client, deepa.Id));
        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.TooManyRequests],
            answers.Select(answer => answer.StatusCode).Order());
        Array.ForEach(answers, answer => answer.Dispose());

        people.Api.Registration.Clock.Advance(ConnectionRules.Window);
        using var tomorrow = await people.AgainAsync(asha);
        await SentAsync(tomorrow.Client, bikash.Id);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = new ConnectionsApi();
        await AssertClosedAsync(people.Api, client => SendAsync(client, Guid.NewGuid()));

        using var asha = await people.VisibleAsync();
        using var hidden = await people.HiddenAsync();
        using var bikash = await people.VisibleAsync();

        using var tooLong = await SendAsync(asha.Client, bikash.Id, new string('a', 201));
        await AssertProblemAsync(tooLong, HttpStatusCode.BadRequest, "invalid_introduction");
        foreach (var contact in new[]
        {
            "Call me on 9841-234-567", "Call me on ९८४१२३४५६७", "Write to asha@example.com",
            "See https://example.com/asha"
        })
        {
            using var refused = await SendAsync(asha.Client, bikash.Id, contact);
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "contact_details_not_allowed");
        }

        using var rude = await SendAsync(asha.Client, bikash.Id, "Hello b.i.t.c.h");
        await AssertProblemAsync(rude, HttpStatusCode.BadRequest, "text_not_allowed");
        using var oneself = await SendAsync(asha.Client, asha.Id);
        await AssertProblemAsync(oneself, HttpStatusCode.BadRequest, "invalid_input");

        // Nobody can appear to a stranger without being asked to show themselves first (C13).
        using var fromHidden = await SendAsync(hidden.Client, bikash.Id);
        await AssertProblemAsync(fromHidden, HttpStatusCode.Conflict, "profile_hidden");

        // Unknown, hidden, suspended and blocked people cannot be told apart.
        using var suspended = await people.VisibleAsync();
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", suspended.Id);
        using var blocker = await people.VisibleAsync();
        await SafetyApi.DoneAsync(SafetyApi.BlockAsync(blocker.Client, asha.Id));
        foreach (var other in new[] { Guid.NewGuid(), hidden.Id, suspended.Id, blocker.Id })
        {
            using var refused = await SendAsync(asha.Client, other);
            await AssertProblemAsync(refused, HttpStatusCode.NotFound, "not_found");
        }

        people.Switches.On.Remove(DiscoveryFeature.People);
        using var closed = await SendAsync(asha.Client, bikash.Id);
        await AssertProblemAsync(closed, HttpStatusCode.NotFound, "not_found");
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.connections WHERE requester_id = $1", asha.Id));
    }
}
