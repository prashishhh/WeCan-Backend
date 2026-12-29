using System.Net;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.CommunityPostsApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListCommunityPosts: the newest first, for those who may read them.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListCommunityPostsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        var first = await SavedAsync(PostAsync(asha.Client, id));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        var second = await SavedAsync(PostAsync(bikash.Client, id));
        await SavedAsync(ReplyAsync(asha.Client, second));

        // Everyone reads a public community.
        var items = await ItemsAsync(PostsAsync(chandra.Client, id));
        Assert.Equal([second, first], items.Select(item => item!["postId"]!.GetValue<Guid>()));
        Assert.Equal([1, 0], items.Select(item => item!["replies"]!.GetValue<int>()));
        Assert.All(items, item => Assert.False(item!["canDelete"]!.GetValue<bool>()));
        Assert.All(await ItemsAsync(PostsAsync(asha.Client, id)), item => Assert.True(item!["canDelete"]!.GetValue<bool>()));
        Assert.Equal([true, false], (await ItemsAsync(PostsAsync(bikash.Client, id)))
            .Select(item => item!["canDelete"]!.GetValue<bool>()));
        using var page = await PostsAsync(chandra.Client, id, "?limit=1");
        var cursor = (await AccountNamesApi.OkAsync(page))["nextCursor"]!.GetValue<string>();
        Assert.Equal([first], await ReadPostsAsync(chandra.Client, id, "?limit=1&cursor=" + cursor));
        var empty = await OpenedByStaffAsync(people, bikash.Client);
        Assert.Empty(await ReadPostsAsync(chandra.Client, empty));
    }

    [Fact]
    public async Task TheRoleOfTheAuthorIsTheOneTheyHaveNowAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        var own = await SavedAsync(PostAsync(asha.Client, id));
        var post = await SavedAsync(PostAsync(bikash.Client, id));
        var reply = await SavedAsync(ReplyAsync(bikash.Client, own));

        async Task AssertRoleAsync(string? role)
        {
            var items = await ItemsAsync(PostsAsync(chandra.Client, id));
            Assert.Equal(role, items.Single(item => item!["postId"]!.GetValue<Guid>() == post)!["authorRole"]
                ?.GetValue<string>());
            Assert.Equal("owner", items.Single(item => item!["postId"]!.GetValue<Guid>() == own)!["authorRole"]!
                .GetValue<string>());
            var opened = await ReadAsync(chandra.Client, post);
            Assert.Equal(role, opened["authorRole"]?.GetValue<string>());
            Assert.Equal(bikash.Id, opened["author"]!["userId"]!.GetValue<Guid>());
            Assert.Equal(role, Assert.Single(await ItemsAsync(RepliesAsync(chandra.Client, own)))!["authorRole"]
                ?.GetValue<string>());
        }

        await AssertRoleAsync("member");
        foreach (var role in new[] { "moderator", "admin" })
        {
            await DoneAsync(RoleAsync(asha.Client, id, bikash.Id, role));
            await AssertRoleAsync(role);
        }

        // The words stay after the person left, and their role does not.
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        await AssertRoleAsync(null);
        await SavedAsync(ReplyAsync(asha.Client, own, "Another"));
        await DoneAsync(DeleteReplyAsync(asha.Client, reply));
        var replies = await ItemsAsync(RepliesAsync(chandra.Client, own));
        Assert.Equal([null, "owner"], replies.Select(item => item!["authorRole"]?.GetValue<string>()));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => PostsAsync(client, Guid.NewGuid()));
        var id = await OpenedByStaffAsync(people, asha.Client, ("visibility", "private"));
        await SavedAsync(PostAsync(asha.Client, id));
        await RoleRequiredAsync(PostsAsync(bikash.Client, id));
        await JoinedAsync(bikash.Client, id);
        Assert.Single(await ReadPostsAsync(bikash.Client, id));
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        await RoleRequiredAsync(PostsAsync(bikash.Client, id));
        Assert.False(await ChangedAsync(asha.Client, id, Plan(("visibility", "invite_only"))));
        await NotFoundAsync(PostsAsync(bikash.Client, id));
        await RefusedAsync(PostsAsync(asha.Client, id, "?limit=51"), HttpStatusCode.BadRequest, "invalid_input");
        await RefusedAsync(PostsAsync(asha.Client, id, "?cursor=x"), HttpStatusCode.BadRequest, "invalid_input");
    }

    [Fact]
    public async Task ABlockHidesTextsBothWaysAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, chandra.Client);
        await JoinedAsync(asha.Client, id);
        await JoinedAsync(bikash.Client, id);
        var ashas = await SavedAsync(PostAsync(asha.Client, id));
        var bikashs = await SavedAsync(PostAsync(bikash.Client, id));
        var open = await SavedAsync(PostAsync(chandra.Client, id));
        await SavedAsync(ReplyAsync(asha.Client, open, "From Asha"));
        await SavedAsync(ReplyAsync(bikash.Client, open, "From Bikash"));
        await DoneAsync(BlockAsync(asha.Client, bikash.Id));
        Assert.DoesNotContain(bikashs, await ReadPostsAsync(asha.Client, id));
        Assert.DoesNotContain(ashas, await ReadPostsAsync(bikash.Client, id));
        Assert.Equal(["From Asha"], await ReadRepliesAsync(asha.Client, open));
        Assert.Equal(["From Bikash"], await ReadRepliesAsync(bikash.Client, open));
        Assert.Equal(1, (await ReadAsync(bikash.Client, open))["replies"]!.GetValue<int>());
        Assert.Equal(2, (await ReadAsync(chandra.Client, open))["replies"]!.GetValue<int>());
        await NotFoundAsync(PostOfAsync(bikash.Client, ashas));
        await NotFoundAsync(RepliesAsync(bikash.Client, ashas));
        await NotFoundAsync(ReplyAsync(bikash.Client, ashas));
    }
}
