using System.Net;
using System.Text.Json.Nodes;
using WeCan.Domain.Features.Activities;
using Xunit;
using static WeCan.Api.IntegrationTests.ActivitiesApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>PublishActivity: a finished draft of a person with a checked photo becomes public.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class PublishActivityTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await DraftedAsync(people, asha.Client);
        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ActAsync(asha.Client, id, "publish")));
        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.NoContent, answer.StatusCode));
        Array.ForEach(answers, answer => answer.Dispose());
        Assert.Equal("published", (await OpenedAsync(bikash.Client, id))["card"]!["status"]!.GetValue<string>());

        var chat = await ChatApi.ChatAsync(asha.Client, await ChatOfAsync(asha.Client, id));
        Assert.Equal("activity", chat["kind"]!.GetValue<string>());
        Assert.Equal(id, chat["activity"]!["activityId"]!.GetValue<Guid>());
        Assert.Equal("Morning walk", chat["activity"]!["title"]!.GetValue<string>());
        Assert.Null(chat["person"]);
        Assert.Empty(chat["metThrough"]!.AsArray());
        Assert.True(chat["canSend"]!.GetValue<bool>());
    }

    [Fact]
    public async Task ALateOrCancelledDraftStaysHiddenAsync()
    {
        await using var people = ActivitiesApi.People();
        using var asha = await people.VisibleAsync();

        var cancelled = await DraftedAsync(people, asha.Client);
        await DoneAsync(ActAsync(asha.Client, cancelled, "cancel"));
        await ConflictAsync(ActAsync(asha.Client, cancelled, "publish"), "activity_closed");
        var late = await DraftedAsync(people, asha.Client);
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(2));
        using var again = await people.AgainAsync(asha);
        await ConflictAsync(ActAsync(again.Client, late, "publish"), "already_started");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = ActivitiesApi.People();
        await AssertGuardedAsync(people, client => ActAsync(client, Guid.NewGuid(), "publish"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await DraftedAsync(people, asha.Client);
        await NotFoundAsync(ActAsync(bikash.Client, id, "publish"));

        // A draft can be written before staff approved a photo, and waits for that.
        await StaffApi.OwnerAsync("DELETE FROM wecan.media_files WHERE owner_id = $1", asha.Id);
        using var refused = await ActAsync(asha.Client, id, "publish");
        var problem = await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.Conflict,
            "profile_incomplete");
        Assert.Equal("photo", Assert.Single(problem["missing"]!.AsArray())!.GetValue<string>());
    }
}
