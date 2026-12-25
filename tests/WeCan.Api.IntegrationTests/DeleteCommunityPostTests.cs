using System.Net;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.CommunityPostsApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DeleteCommunityPost: the text is gone, and the replies of others stay.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DeleteCommunityPostTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        var post = await SavedAsync(PostAsync(bikash.Client, id));
        var alone = await SavedAsync(PostAsync(bikash.Client, id));
        var reply = await SavedAsync(ReplyAsync(asha.Client, post));
        Assert.Equal(["community_replied"], await ToldAsync(people, bikash.Client, post));

        // An author keeps this right after leaving.
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        await DoneAsync(DeletePostAsync(bikash.Client, post));
        await DoneAsync(DeletePostAsync(bikash.Client, post));
        await DoneAsync(DeletePostAsync(bikash.Client, alone));
        Assert.Empty(await ToldAsync(people, bikash.Client, post));
        var left = Assert.Single(await ItemsAsync(PostsAsync(asha.Client, id)))!;
        Assert.Equal(post, left["postId"]!.GetValue<Guid>());
        Assert.Null(left["text"]);
        Assert.Null(left["author"]);
        Assert.False(left["canDelete"]!.GetValue<bool>());
        Assert.Equal(["I do."], await ReadRepliesAsync(asha.Client, post));
        await ConflictAsync(ReplyAsync(asha.Client, post), "post_deleted");
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.community_posts WHERE author_id = $1 AND text IS NOT NULL", bikash.Id));

        // Without the last reply, nothing of it is left to show.
        await DoneAsync(DeleteReplyAsync(asha.Client, reply));
        Assert.Empty(await ReadPostsAsync(asha.Client, id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        await AssertGuardedAsync(people, client => DeletePostAsync(client, Guid.NewGuid()));
        await AssertDeletedByModeratorsAsync(people, (author, id) => SavedAsync(PostAsync(author.Client, id)),
            DeletePostAsync);
    }
}
