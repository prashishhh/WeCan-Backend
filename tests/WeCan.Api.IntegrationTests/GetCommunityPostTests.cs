using System.Net;
using WeCan.Domain.Features.Communities;
using Xunit;
using static WeCan.Api.IntegrationTests.CommunitiesApi;
using static WeCan.Api.IntegrationTests.CommunityPostsApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>GetCommunityPost: one post, from a notification for example.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class GetCommunityPostTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await OpenedByStaffAsync(people, asha.Client);
        var post = await SavedAsync(PostAsync(asha.Client, id));
        var read = await ReadAsync(bikash.Client, post);
        Assert.Equal(Text, read["text"]!.GetValue<string>());
        Assert.Equal(asha.Id, read["author"]!["userId"]!.GetValue<Guid>());
        Assert.Equal(people.Api.Registration.Clock.GetUtcNow(), read["writtenAt"]!.GetValue<DateTimeOffset>());

        // A closed community stays readable for its members.
        await JoinedAsync(bikash.Client, id);
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        Assert.Equal(Text, (await ReadAsync(bikash.Client, post))["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = CommunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        await AssertGuardedAsync(people, client => PostOfAsync(client, Guid.NewGuid()));
        var id = await OpenedByStaffAsync(people, asha.Client, ("visibility", "private"));
        await JoinedAsync(bikash.Client, id);
        var post = await SavedAsync(PostAsync(asha.Client, id));
        await NotFoundAsync(PostOfAsync(chandra.Client, post));
        await DoneAsync(RemoveAsync(asha.Client, id, bikash.Id));
        await NotFoundAsync(PostOfAsync(bikash.Client, post));
        await DoneAsync(DeletePostAsync(asha.Client, post));
        await NotFoundAsync(PostOfAsync(asha.Client, post));
    }
}
