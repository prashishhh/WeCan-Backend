using System.Net;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.CommunityPostsApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>MarkCommunityRead: a member sees how much is new, and nobody else does.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class MarkCommunityReadTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await SavedAsync(PostAsync(asha.Client, id));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await JoinedAsync(bikash.Client, id);
        Assert.Equal("0", await CardAsync(bikash.Client, id, "newPosts"));
        Assert.Null(await CardAsync(chandra.Client, id, "newPosts"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        var second = await SavedAsync(PostAsync(asha.Client, id));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        var third = await SavedAsync(PostAsync(asha.Client, id));
        await SavedAsync(PostAsync(bikash.Client, id));
        Assert.Equal("2", await CardAsync(bikash.Client, id, "newPosts"));
        await DoneAsync(MarkReadAsync(bikash.Client, id, second));
        Assert.Equal("1", await CardAsync(bikash.Client, id, "newPosts"));
        await DoneAsync(MarkReadAsync(bikash.Client, id, third));
        await DoneAsync(MarkReadAsync(bikash.Client, id, second));
        Assert.Equal("0", await CardAsync(bikash.Client, id, "newPosts"));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => MarkReadAsync(client, Guid.NewGuid(), Guid.NewGuid()));
        var id = await OpenedByStaffAsync(people, asha.Client);
        var other = await OpenedByStaffAsync(people, bikash.Client);
        var post = await SavedAsync(PostAsync(asha.Client, id));
        await RoleRequiredAsync(MarkReadAsync(bikash.Client, id, post));
        await NotFoundAsync(MarkReadAsync(bikash.Client, other, post));
        await NotFoundAsync(MarkReadAsync(bikash.Client, Guid.NewGuid(), post));
    }
}
