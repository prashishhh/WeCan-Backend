using System.Net;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.CommunityPostsApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListCommunityReplies: the oldest first, with the places of deleted ones.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListCommunityRepliesTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        var post = await SavedAsync(PostAsync(asha.Client, id));
        Assert.Empty(await ReadRepliesAsync(bikash.Client, post));
        var first = await SavedAsync(ReplyAsync(asha.Client, post, "One"));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await SavedAsync(ReplyAsync(asha.Client, post, "Two"));
        await DoneAsync(DeleteReplyAsync(asha.Client, first));
        Assert.Equal([null, "Two"], await ReadRepliesAsync(bikash.Client, post));
        using var page = await RepliesAsync(bikash.Client, post, "?limit=1");
        var body = await AccountNamesApi.OkAsync(page);
        Assert.Null(body["items"]![0]!["author"]);
        var rest = await ItemsAsync(RepliesAsync(bikash.Client, post,
            "?limit=1&cursor=" + body["nextCursor"]!.GetValue<string>()));
        Assert.Equal(asha.Id, Assert.Single(rest)!["author"]!["userId"]!.GetValue<Guid>());
        Assert.False(rest[0]!["canDelete"]!.GetValue<bool>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => RepliesAsync(client, Guid.NewGuid()));
        var id = await OpenedByStaffAsync(people, asha.Client, ("visibility", "private"));
        var post = await SavedAsync(PostAsync(asha.Client, id));
        await NotFoundAsync(RepliesAsync(bikash.Client, post));
        await NotFoundAsync(RepliesAsync(asha.Client, Guid.NewGuid()));
        await RefusedAsync(RepliesAsync(asha.Client, post, "?limit=0"), HttpStatusCode.BadRequest, "invalid_input");
    }
}
