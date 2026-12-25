using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListEventUpdates: for the organizer and registered people, the newest first.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListEventUpdatesTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await AnnouncedAsync(asha.Client, id, "First");
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await AnnouncedAsync(asha.Client, id, "Second");
        await DoneAsync(RegisterAsync(bikash.Client, id));
        Assert.Equal(["Second", "First"], await TextsAsync(bikash.Client, id));
        using var response = await UpdatesAsync(asha.Client, id, "?limit=1");
        var cursor = (await AccountNamesApi.OkAsync(response))["nextCursor"]!.GetValue<string>();
        Assert.Equal(["First"], await TextsAsync(asha.Client, id, $"?limit=1&cursor={cursor}"));
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));
        Assert.Equal(2, (await TextsAsync(bikash.Client, id)).Length);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await AssertGuardedAsync(people, client => UpdatesAsync(client, Guid.NewGuid()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await NotFoundAsync(UpdatesAsync(bikash.Client, id));
        await RefusedAsync(UpdatesAsync(asha.Client, id, "?cursor=x"), HttpStatusCode.BadRequest, "invalid_input");
    }
}
