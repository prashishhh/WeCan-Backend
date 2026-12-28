using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RegisterForEvent: one seat for each person, and never more than there are.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RegisterForEventTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RegisterAsync(bikash.Client, id)));
        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode));
        Array.ForEach(answers, answer => answer.Dispose());
        Assert.Equal("1", await CardAsync(asha.Client, id, "registered"));
        Assert.Equal(["event_registered"], await ToldAsync(people, bikash.Client, id));
        await DoneAsync(UnregisterAsync(bikash.Client, id));
        await DoneAsync(RegisterAsync(bikash.Client, id));
        Assert.Equal("registered", await CardAsync(bikash.Client, id, "mine"));
    }

    [Fact]
    public async Task TheLastSeatIsGivenOnceAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        using var deepa = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client, ("capacity", 1));
        var answers = await Task.WhenAll(new[] { bikash, chandra, deepa }
            .Select(person => RegisterAsync(person.Client, id)));
        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.NoContent);
        foreach (var refused in answers.Where(answer => answer.StatusCode != HttpStatusCode.NoContent))
        {
            await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.Conflict, "event_full");
        }

        Array.ForEach(answers, answer => answer.Dispose());
        Assert.Equal("1", await CardAsync(asha.Client, id, "registered"));
    }

    [Fact]
    public async Task RegistrationEndsWhenTheOrganizerWantsAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var ends = people.Api.Registration.Clock.GetUtcNow().AddDays(1);
        var id = await PublishedAsync(people, asha.Client, ("registrationEndsAt", ends));
        var open = await PublishedAsync(people, asha.Client);
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(1));
        using var again = await people.AgainAsync(bikash);
        await ConflictAsync(RegisterAsync(again.Client, id), "registration_closed");
        await DoneAsync(RegisterAsync(again.Client, open));
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(1));
        using var later = await people.AgainAsync(bikash);
        await ConflictAsync(RegisterAsync(later.Client, id), "registration_closed");
    }

    [Fact]
    public async Task TheCardSaysBeforehandWhetherRegisteringWorksAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await DraftedAsync(people, asha.Client, ("capacity", 1));
        Assert.False(await CanRegisterAsync(asha.Client));
        await PublishAsync(asha.Client, id);
        Assert.True(await DecideAsync(people, id, approve: true));
        Assert.False(await CanRegisterAsync(asha.Client));
        Assert.True(await CanRegisterAsync(bikash.Client));
        await DoneAsync(RegisterAsync(bikash.Client, id));
        Assert.False(await CanRegisterAsync(bikash.Client));
        Assert.False(await CanRegisterAsync(chandra.Client));
        await ConflictAsync(RegisterAsync(chandra.Client, id), "event_full");

        // Whoever gave the seat back may come again. Whoever was removed may not.
        await DoneAsync(UnregisterAsync(bikash.Client, id));
        Assert.True(await CanRegisterAsync(bikash.Client));
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await DoneAsync(RemoveAsync(asha.Client, id, bikash.Id));
        Assert.False(await CanRegisterAsync(bikash.Client));
        await ConflictAsync(RegisterAsync(bikash.Client, id), "registration_closed");
        Assert.True(await CanRegisterAsync(chandra.Client));

        var ends = people.Api.Registration.Clock.GetUtcNow().AddDays(1);
        Assert.False(await ChangedAsync(asha.Client, id, Plan(people, ("registrationEndsAt", ends))));
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(1));
        using var late = await people.AgainAsync(chandra);
        Assert.False(await CanRegisterAsync(late.Client));
        await ConflictAsync(RegisterAsync(late.Client, id), "registration_closed");

        async Task<bool> CanRegisterAsync(HttpClient client) =>
            (await OpenedAsync(client, id))["card"]!["canRegister"]!.GetValue<bool>();
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await AssertGuardedAsync(people, client => RegisterAsync(client, Guid.NewGuid()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await ConflictAsync(RegisterAsync(asha.Client, id), "own_event");
        await NotFoundAsync(RegisterAsync(bikash.Client, Guid.NewGuid()));
        using var newcomer = await people.HiddenAsync();
        await ConflictAsync(RegisterAsync(newcomer.Client, id), "profile_incomplete");
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        await NotFoundAsync(RegisterAsync(bikash.Client, id));
    }
}
