using System.Net;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.CommunityPostsApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>CreateCommunityPost: a member writes once, however often the app sends it.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class CreateCommunityPostTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        var clientId = Guid.NewGuid();
        var post = await SavedAsync(PostAsync(bikash.Client, id, " Walk at 6?\r\nSee https://example.com or 9841234567 ",
            clientId));
        Assert.Equal(post, await SavedAsync(PostAsync(bikash.Client, id, "Sent again", clientId)));
        var read = await ReadAsync(asha.Client, post);
        Assert.Equal("Walk at 6?\nSee https://example.com or 9841234567", read["text"]!.GetValue<string>());
        Assert.Equal(bikash.Id, read["author"]!["userId"]!.GetValue<Guid>());
        Assert.Equal(id, read["communityId"]!.GetValue<Guid>());
        Assert.Equal([post], await ReadPostsAsync(asha.Client, id));

        // The same identifier of another person is another post.
        Assert.NotEqual(post, await SavedAsync(PostAsync(asha.Client, id, clientId: clientId)));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => PostAsync(client, Guid.NewGuid()));
        using var deepa = await people.VisibleAsync();
        var (id, check) = await SentToStaffAsync(asha.Client);
        await ConflictAsync(PostAsync(asha.Client, id), "not_open");
        await StaffApi.OwnerAsync("SELECT wecan.decide_check($1, true, NULL, NULL, $2)", check,
            people.Api.Registration.Clock.GetUtcNow());
        await RoleRequiredAsync(PostAsync(bikash.Client, id));
        await NotFoundAsync(PostAsync(bikash.Client, Guid.NewGuid()));
        await JoinedAsync(bikash.Client, id);
        foreach (var text in new[] { "", " ", "a\0b", new string('a', CommunityRules.PostMaxLength + 1) })
        {
            await RefusedAsync(PostAsync(bikash.Client, id, text), HttpStatusCode.BadRequest, "invalid_input");
        }

        await RefusedAsync(PostAsync(bikash.Client, id, clientId: Guid.Empty), HttpStatusCode.BadRequest,
            "invalid_input");
        await RefusedAsync(PostAsync(bikash.Client, id, "This is MUJI"), HttpStatusCode.BadRequest,
            "text_not_allowed");

        // Staff took the photo that the person joined with.
        await StaffApi.OwnerAsync("SELECT wecan.remove_photo(id, now()) FROM wecan.media_files WHERE owner_id = $1",
            bikash.Id);
        await ConflictAsync(PostAsync(bikash.Client, id), "profile_incomplete");
        await DoneAsync(RemoveAsync(asha.Client, id, bikash.Id, ban: true));
        await NotFoundAsync(PostAsync(bikash.Client, id));
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        await ConflictAsync(PostAsync(asha.Client, id), "community_closed");
        var ownerless = await OwnerlessAsync(people, deepa, chandra);
        await ConflictAsync(PostAsync(chandra.Client, ownerless), "read_only");
    }

    // A deleted post still counts, and twenty at once do not pass the limit either.
    [Fact]
    public async Task OnePersonWritesTwentyPostsADayAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        await JoinedAsync(bikash.Client, id);
        var first = await SavedAsync(PostAsync(bikash.Client, id));
        await DoneAsync(DeletePostAsync(bikash.Client, first));
        var answers = await Task.WhenAll(Enumerable.Range(0, CommunityRules.PostsPerWindow + 2)
            .Select(_ => PostAsync(bikash.Client, id)));
        Assert.Equal(CommunityRules.PostsPerWindow - 1, answers.Count(item => item.StatusCode is HttpStatusCode.Created));
        var refused = answers.Where(item => item.StatusCode is not HttpStatusCode.Created).ToArray();
        Assert.All(refused, item => Assert.Equal(HttpStatusCode.TooManyRequests, item.StatusCode));
        Assert.All(refused, item => Assert.NotNull(item.Headers.RetryAfter));
        foreach (var answer in answers)
        {
            answer.Dispose();
        }

        await SavedAsync(PostAsync(asha.Client, id));
        people.Api.Registration.Clock.Advance(CommunityRules.Window);
        using var later = await people.AgainAsync(bikash);
        await SavedAsync(PostAsync(later.Client, id));
    }
}
