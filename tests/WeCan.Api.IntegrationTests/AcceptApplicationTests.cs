using System.Net;
using WeCan.Domain.Features.Opportunities;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.OpportunitiesApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>AcceptApplication: the private chat of the two people opens and stays.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class AcceptApplicationTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var first = await AppliedAsync(bikash.Client, id);
        var second = await AppliedAsync(chandra.Client, id);
        var chat = await AcceptedAsync(asha.Client, id, first);
        Assert.Equal(chat, await AcceptedAsync(asha.Client, id, first));
        Assert.Equal(["application_accepted"], await ToldAsync(people, bikash.Client, id));
        Assert.Contains("application_received", await ToldAsync(people, asha.Client, id));
        var own = (await OpenedAsync(bikash.Client, id))["application"]!;
        Assert.Equal(("accepted", chat), (own["status"]!.GetValue<string>(), own["conversationId"]!.GetValue<Guid>()));
        Assert.Equal([first], await ReceivedAsync(asha.Client, id, "accepted"));

        // Applying again answers with the chat, and accepting connects nobody.
        using (var again = await ApplyAsync(bikash.Client, id))
        {
            Assert.Equal(chat, (await AccountNamesApi.OkAsync(again))["conversationId"]!.GetValue<Guid>());
        }

        Assert.Empty(await ItemsAsync(ConnectionsApi.ListAsync(bikash.Client)));

        // Somebody who waits can be accepted after the listing closed, and the chats stay open.
        await DoneAsync(ActAsync(asha.Client, id, "close"));
        var other = await AcceptedAsync(asha.Client, id, second);
        Assert.NotEqual(chat, other);
        Assert.DoesNotContain("application_received", await ToldAsync(people, asha.Client, id));
        people.Api.Registration.Clock.Advance(TimeSpan.FromDays(90));
        await ModerationApi.CleanUpAsync(people.Api, "opportunities");
        using var later = await people.AgainAsync(bikash);
        await ChatApi.WrittenAsync(later.Client, chat, "Shall we meet?");
    }

    [Fact]
    public async Task AnAnswerAndAWithdrawalAtOnceLeaveOneResultAsync()
    {
        await using var people = OpportunitiesApi.People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        for (var round = 0; round < OpportunityRules.ApplicationsPerListing; round++)
        {
            var application = await AppliedAsync(bikash.Client, id);
            var answers = await Task.WhenAll(AnswerAsync(asha.Client, id, application, "accept"),
                AnswerAsync(bikash.Client, id, application, "withdraw"));
            Assert.Single(answers, answer => answer.IsSuccessStatusCode);
            await DiscoveryProfileApi.AssertProblemAsync(answers.Single(answer => !answer.IsSuccessStatusCode),
                HttpStatusCode.Conflict, "application_closed");
            var accepted = answers[0].IsSuccessStatusCode;
            Array.ForEach(answers, answer => answer.Dispose());
            Assert.Equal(accepted ? ApplicationState.Accepted : ApplicationState.Withdrawn,
                await ApplicationStateAsync(application));
            Assert.Equal(accepted ? 1 : 0, await people.Api.Registration.CountAsync(
                "SELECT count(*) FROM wecan.conversation_links WHERE source_id = $1", application));
            if (accepted)
            {
                break;
            }
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = OpportunitiesApi.People();
        await AssertGuardedAsync(people, client => AnswerAsync(client, Guid.NewGuid(), Guid.NewGuid(), "accept"));
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();

        var id = await PublishedAsync(people, asha.Client);
        var other = await PublishedAsync(people, asha.Client);
        var application = await AppliedAsync(bikash.Client, id);
        await NotFoundAsync(AnswerAsync(bikash.Client, id, application, "accept"));
        await NotFoundAsync(AnswerAsync(chandra.Client, id, application, "accept"));
        await NotFoundAsync(AnswerAsync(asha.Client, other, application, "accept"));

        // Nobody can meet a person who is suspended, and their application ended with it.
        var gone = await AppliedAsync(chandra.Client, id);
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", chandra.Id);
        Assert.Equal(ApplicationState.Withdrawn, await ApplicationStateAsync(gone));
        await NotFoundAsync(AnswerAsync(asha.Client, id, gone, "accept"));

        await DoneAsync(AnswerAsync(asha.Client, id, application, "decline"));
        await ConflictAsync(AnswerAsync(asha.Client, id, application, "accept"), "application_closed");
        Assert.Equal(0, await people.Api.Registration.CountAsync(
            "SELECT count(*) FROM wecan.conversation_links WHERE source_id = $1", application));
    }
}
