using System.Net;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.CommunityPostsApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CreateCommunityReply: a member answers a post, and its author hears about it once.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CreateCommunityReplyTests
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
        await JoinedAsync(chandra.Client, id);
        var post = await SavedAsync(PostAsync(asha.Client, id));
        var clientId = Guid.NewGuid();
        var reply = await SavedAsync(ReplyAsync(bikash.Client, post, " I do. ", clientId));
        Assert.Equal(reply, await SavedAsync(ReplyAsync(bikash.Client, post, "Again", clientId)));
        await SavedAsync(ReplyAsync(asha.Client, post, "Thanks"));
        Assert.Equal(["community_replied"], await ToldAsync(people, asha.Client, post));
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await SavedAsync(ReplyAsync(chandra.Client, post, "Me too"));

        // The newer reply takes the place of the first in the author's list.
        Assert.Equal(["community_replied"], await ToldAsync(people, asha.Client, post));
        var told = Assert.Single(await ItemsAsync(NotificationsAsync(asha.Client)),
            item => item!["subjectId"]!.GetValue<Guid>() == post)!;
        Assert.Equal(chandra.Id, told["actor"]!["userId"]!.GetValue<Guid>());
        Assert.Equal(["I do.", "Thanks", "Me too"], await ReadRepliesAsync(bikash.Client, post));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => ReplyAsync(client, Guid.NewGuid()));
        var id = await OpenedByStaffAsync(people, asha.Client);
        var post = await SavedAsync(PostAsync(asha.Client, id));
        await RoleRequiredAsync(ReplyAsync(bikash.Client, post));
        await NotFoundAsync(ReplyAsync(bikash.Client, Guid.NewGuid()));
        await JoinedAsync(bikash.Client, id);
        foreach (var text in new[] { " ", new string('a', CommunityRules.ReplyMaxLength + 1) })
        {
            await RefusedAsync(ReplyAsync(bikash.Client, post, text), HttpStatusCode.BadRequest, "invalid_input");
        }

        await RefusedAsync(ReplyAsync(bikash.Client, post, "muji"), HttpStatusCode.BadRequest,
            "text_not_allowed");
        await StaffApi.OwnerAsync("""
            INSERT INTO wecan.community_replies (id, post_id, author_id, client_id, text, created_at)
            SELECT gen_random_uuid(), $1, $2, gen_random_uuid(), 'Yes', $3 FROM generate_series(1, 99)
            """, post, bikash.Id, people.Api.Registration.Clock.GetUtcNow());
        await SavedAsync(ReplyAsync(bikash.Client, post));
        await RefusedAsync(ReplyAsync(bikash.Client, post), HttpStatusCode.TooManyRequests, "rate_limited");
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        await ConflictAsync(ReplyAsync(asha.Client, post), "community_closed");
        await NotFoundAsync(ReplyAsync(chandra.Client, post));
    }

    [Fact]
    public async Task AnAuthorWhoCannotReadItAnyMoreIsNotToldAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client, ("visibility", "private"));
        await JoinedAsync(bikash.Client, id);
        await JoinedAsync(chandra.Client, id);
        var post = await SavedAsync(PostAsync(bikash.Client, id));
        await DoneAsync(ActAsync(bikash.Client, id, "leave"));
        await SavedAsync(ReplyAsync(chandra.Client, post));
        Assert.Empty(await ToldAsync(people, bikash.Client, post));
    }
}
