using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListEventRegistrations: display names for the organizer, and for nobody else.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListEventRegistrationsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await DoneAsync(RegisterAsync(chandra.Client, id));
        Assert.Equal([chandra.Id, bikash.Id], await RegisteredAsync(asha.Client, id));
        using var response = await RegistrationsAsync(asha.Client, id, "?limit=1");
        var page = await AccountNamesApi.OkAsync(response);
        Assert.Equal(["displayName", "registeredAt", "userId"],
            page["items"]![0]!.AsObject().Select(member => member.Key).Order());
        Assert.Equal([bikash.Id],
            await RegisteredAsync(asha.Client, id, $"?cursor={page["nextCursor"]!.GetValue<string>()}"));
        await DoneAsync(UnregisterAsync(chandra.Client, id));
        Assert.Equal([bikash.Id], await RegisteredAsync(asha.Client, id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = EventsApi.People();
        await AssertGuardedAsync(people, client => RegistrationsAsync(client, Guid.NewGuid()));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        await DoneAsync(RegisterAsync(bikash.Client, id));
        await NotFoundAsync(RegistrationsAsync(bikash.Client, id));
        await RefusedAsync(RegistrationsAsync(asha.Client, id, "?limit=51"), HttpStatusCode.BadRequest,
            "invalid_input");
    }
}
