using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.EventsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Events that belong to a community.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CommunityEventTests
{
    [Fact]
    public async Task ThePageOfACommunityShowsItsMembersMoreAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        await CommunitiesApi.JoinedAsync(bikash.Client, id);
        var forAll = await PublishedAsync(people, bikash.Client, ("communityId", id));
        var forMembers = await PublishedAsync(people, bikash.Client, ("communityId", id), ("visibility", "community"));
        Assert.Equal(new[] { forAll, forMembers }.Order(), (await SeenAsync(asha.Client, $"?community={id}")).Order());
        Assert.Equal([forAll], await SeenAsync(chandra.Client, $"?community={id}"));
        Assert.Equal("Lakeside walkers",
            (await OpenedAsync(chandra.Client, forAll))["card"]!["community"]!["name"]!.GetValue<string>());
        await NotFoundAsync(EventsApi.GetAsync(chandra.Client, forMembers));
        await NotFoundAsync(RegisterAsync(chandra.Client, forMembers));
        await DoneAsync(RegisterAsync(asha.Client, forMembers));

        // Without its organizer in the community, the event is not one of the community any more.
        await DoneAsync(CommunitiesApi.RemoveAsync(asha.Client, id, bikash.Id));
        Assert.Empty(await SeenAsync(asha.Client, $"?community={id}"));
        Assert.Null((await OpenedAsync(chandra.Client, forAll))["card"]!["community"]);
        Assert.Equal("registered", await CardAsync(asha.Client, forMembers, "mine"));
    }

    [Fact]
    public async Task OnlyMembersPlanForACommunityAsync()
    {
        await using var people = EventsApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await CommunitiesApi.OpenedByStaffAsync(people, asha.Client);
        await RefusedAsync(CreateAsync(bikash.Client, Plan(people, ("communityId", id))), HttpStatusCode.BadRequest,
            "invalid_input");
        await CommunitiesApi.JoinedAsync(bikash.Client, id);
        var draft = await DraftedAsync(people, bikash.Client, ("communityId", id));
        await DoneAsync(CommunitiesApi.ActAsync(bikash.Client, id, "leave"));
        await ConflictAsync(ActAsync(bikash.Client, draft, "publish"), "not_in_community");
        await DoneAsync(UpdateAsync(bikash.Client, draft, Plan(people)));
        Assert.Equal("waiting_for_check", await PublishAsync(bikash.Client, draft));
    }
}
