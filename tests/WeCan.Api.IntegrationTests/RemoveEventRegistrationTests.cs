using Xunit;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>RemoveEventRegistration: the person is told, and cannot come back.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class RemoveEventRegistrationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await DoneAsync(RemoveAsync(asha.Client, id, bikash.Id));
        await DoneAsync(RemoveAsync(asha.Client, id, bikash.Id));
        Assert.Equal(["event_registration_removed"], await ToldAsync(people, bikash.Client, id));
        Assert.Empty(await RegisteredAsync(asha.Client, id));
        await ConflictAsync(RegisterAsync(bikash.Client, id), "registration_closed");
        await NotFoundAsync(UnregisterAsync(bikash.Client, id));
        await NotFoundAsync(UpdatesAsync(bikash.Client, id));
        Assert.Null((await OpenedAsync(bikash.Client, id))["onlineLink"]);
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await AssertGuardedAsync(people, client => RemoveAsync(client, Guid.NewGuid(), Guid.NewGuid()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await NotFoundAsync(RemoveAsync(chandra.Client, id, bikash.Id));
        await NotFoundAsync(RemoveAsync(asha.Client, id, chandra.Id));
        await NotFoundAsync(RemoveAsync(asha.Client, id, Guid.NewGuid()));
        await DoneAsync(ActAsync(asha.Client, id, "cancel"));
        await ConflictAsync(RemoveAsync(asha.Client, id, bikash.Id), "event_closed");
    }
}
