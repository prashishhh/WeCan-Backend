using Xunit;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>DeclineApplication: no chat opens, and the answer stands.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class DeclineApplicationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var application = await AppliedAsync(bikash.Client, id);
        await DoneAsync(AnswerAsync(asha.Client, id, application, "decline"));
        await DoneAsync(AnswerAsync(asha.Client, id, application, "decline"));
        Assert.Equal(["application_declined"], await ToldAsync(people, bikash.Client, id));
        Assert.Empty(await ToldAsync(people, asha.Client, id));
        Assert.Equal([application], await ReceivedAsync(asha.Client, id, "declined"));
        var own = (await OpenedAsync(bikash.Client, id))["application"]!;
        Assert.Equal("declined", own["status"]!.GetValue<string>());
        Assert.Null(own["conversationId"]);
        await ConflictAsync(ApplyAsync(bikash.Client, id), "already_applied");
        await ConflictAsync(AnswerAsync(bikash.Client, id, application, "withdraw"), "application_closed");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = OpportunitiesApi.People();
        await AssertGuardedAsync(people, client => AnswerAsync(client, Guid.NewGuid(), Guid.NewGuid(), "decline"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var application = await AppliedAsync(bikash.Client, id);
        await NotFoundAsync(AnswerAsync(bikash.Client, id, application, "decline"));
        await NotFoundAsync(AnswerAsync(asha.Client, id, Guid.NewGuid(), "decline"));
        await AcceptedAsync(asha.Client, id, application);
        await ConflictAsync(AnswerAsync(asha.Client, id, application, "decline"), "application_closed");
    }
}
