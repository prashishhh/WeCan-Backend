using System.Net;
using WeCan.Domain.Features.Events;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SendEventUpdate: registered people are told once, within a daily limit.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SendEventUpdateTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        var attempt = Guid.NewGuid();
        var sent = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => AnnouncedAsync(asha.Client, id, " Bring gloves. ", attempt)));
        Assert.Single(sent.Distinct());
        await AnnouncedAsync(asha.Client, id, "See https://example.com/map or call 9841234567.");
        Assert.Equal(["See https://example.com/map or call 9841234567.", "Bring gloves."],
            (await TextsAsync(bikash.Client, id)).OrderDescending());
        Assert.Equal(["event_registered", "event_updated"],
            (await ToldAsync(people, bikash.Client, id)).Order());
        Assert.DoesNotContain("event_updated", await ToldAsync(people, asha.Client, id));
    }

    [Fact]
    public async Task TheDailyLimitHoldsAgainstSeveralAtOnceAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var answers = await Task.WhenAll(Enumerable.Range(0, 7).Select(_ => AnnounceAsync(asha.Client, id)));
        Assert.Equal(EventRules.UpdatesPerWindow, answers.Count(a => a.StatusCode == HttpStatusCode.Created));
        foreach (var refused in answers.Where(answer => answer.StatusCode != HttpStatusCode.Created))
        {
            await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, "rate_limited");
        }

        Array.ForEach(answers, answer => answer.Dispose());
    }

    [Fact]
    public async Task ItStaysPossibleForAWeekAfterACancellationAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));
        await AnnouncedAsync(asha.Client, id, "Sorry, the lake is frozen.");
        people.Api.Registration.Clock.Advance(EventRules.UpdatesStayOpen);
        using var again = await people.AgainAsync(asha);
        await ConflictAsync(AnnounceAsync(again.Client, id), "event_closed");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await AssertGuardedAsync(people, client => AnnounceAsync(client, Guid.NewGuid()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await NotFoundAsync(AnnounceAsync(bikash.Client, id));
        await ConflictAsync(AnnounceAsync(asha.Client, await DraftedAsync(people, asha.Client)), "not_published");
        await RefusedAsync(AnnounceAsync(asha.Client, id, " "), HttpStatusCode.BadRequest, "invalid_input");
        await RefusedAsync(AnnounceAsync(asha.Client, id, new string('a', 1001)), HttpStatusCode.BadRequest,
            "invalid_input");
        await RefusedAsync(AnnounceAsync(asha.Client, id, clientUpdateId: Guid.Empty), HttpStatusCode.BadRequest,
            "invalid_input");
        await RefusedAsync(AnnounceAsync(asha.Client, id, "You muji"), HttpStatusCode.BadRequest, "text_not_allowed");
    }
}
