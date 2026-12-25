using System.Net;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.CommunityPostsApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DeleteCommunityReply: the text is gone and its place stays.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DeleteCommunityReplyTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        var post = await SavedAsync(PostAsync(asha.Client, id));
        var reply = await SavedAsync(ReplyAsync(bikash.Client, post));
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        await DoneAsync(DeleteReplyAsync(bikash.Client, reply));
        await DoneAsync(DeleteReplyAsync(bikash.Client, reply));
        Assert.Equal([null], await ReadRepliesAsync(asha.Client, post));
        Assert.Equal(0, (await ReadAsync(asha.Client, post))["replies"]!.GetValue<int>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        await AssertGuardedAsync(people, client => DeleteReplyAsync(client, Guid.NewGuid()));
        await AssertDeletedByModeratorsAsync(people, async (author, id) =>
            await SavedAsync(ReplyAsync(author.Client, await SavedAsync(PostAsync(author.Client, id)))), DeleteReplyAsync);
    }
}
