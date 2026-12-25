using System.Net;
using WeCan.Domain.Features.Users;
using Xunit;
using static WeCan.Api.IntegrationTests.ChatApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ListConversations, and what is left of a chat when an account is deleted or a message is reported.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ListConversationsTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        Assert.Empty(await ItemsAsync(ListChatsAsync(asha.Client)));
        var first = await OpenAsync(asha, bikash);
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        var second = await OpenAsync(asha, chandra);
        people.Api.Registration.Clock.Advance(TimeSpan.FromSeconds(1));
        await WrittenAsync(bikash.Client, first, "Hello");
        await WrittenAsync(bikash.Client, first, "Anyone?");

        var chats = await ItemsAsync(ListChatsAsync(asha.Client));
        Assert.Equal([first, second], chats.Select(chat => chat!["conversationId"]!.GetValue<Guid>()));
        Assert.Equal(bikash.Id, chats[0]!["person"]!["userId"]!.GetValue<Guid>());
        Assert.NotNull(chats[0]!["person"]!["photo"]!["small"]);
        Assert.Equal("Anyone?", chats[0]!["lastMessage"]!["text"]!.GetValue<string>());
        Assert.Equal(2, chats[0]!["unreadCount"]!.GetValue<int>());
        Assert.Equal(["connection"], Strings(chats[0]!["metThrough"]));
        Assert.True(chats[0]!["canSend"]!.GetValue<bool>());
        Assert.Null(chats[0]!["closesAt"]);
        Assert.Null(chats[1]!["lastMessage"]);
        Assert.Equal(0, chats[1]!["unreadCount"]!.GetValue<int>());

        using var page = await ListChatsAsync(asha.Client, "?limit=1");
        var cursor = (await AccountNamesApi.OkAsync(page))["nextCursor"]!.GetValue<string>();
        Assert.Equal(second, Assert.Single(await ItemsAsync(ListChatsAsync(asha.Client, $"?limit=1&cursor={cursor}")))!
            ["conversationId"]!.GetValue<Guid>());
        Assert.Equal(first, (await ItemsAsync(ConnectionsApi.ListAsync(bikash.Client)))[0]!["conversationId"]!
            .GetValue<Guid>());

        // A closed chat keeps the name and shows no photo any more.
        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        var closed = await ChatAsync(asha.Client, first);
        Assert.Equal(bikash.Id, closed["person"]!["userId"]!.GetValue<Guid>());
        Assert.Null(closed["person"]!["photo"]);
    }

    [Fact]
    public async Task ADeletedPersonLeavesAnEmptyPlaceAndTheLastOneTakesTheChatAlongAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        await WrittenAsync(asha.Client, chat, "Mine");
        await WrittenAsync(bikash.Client, chat, "Yours");
        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, asha.Email);
        await AssertReadOnlyAsync(bikash.Client, chat);

        people.Api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);
        using var later = await people.AgainAsync(bikash);
        Assert.Null(Assert.Single(await ItemsAsync(ListChatsAsync(later.Client)))!["person"]);
        Assert.Equal([null, "Yours"], await TextsAsync(later.Client, chat));
        await AssertReadOnlyAsync(later.Client, chat);

        await AccountDeletionApi.ScheduleAsync(people.Api.Registration, bikash.Email);
        people.Api.Registration.Clock.Advance(AccountDeletionRules.RecoveryWindow + TimeSpan.FromMinutes(1));
        await AccountDeletionApi.CompleteDueAsync(people.Api.Registration);
        Assert.Equal(0, await people.Api.Registration.CountAsync("""
            SELECT (SELECT count(*) FROM wecan.conversations WHERE id = $1)
                 + (SELECT count(*) FROM wecan.messages WHERE conversation_id = $1)
            """, chat));
    }

    [Fact]
    public async Task AMessageIsReportedByTheOtherMemberAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        var message = (await WrittenAsync(asha.Client, chat, "Something rude"))["messageId"]!.GetValue<Guid>();
        // Its own sender and a stranger learn nothing, and a block does not stop the report.
        foreach (var client in new[] { asha.Client, stranger.Client })
        {
            using var refused = await ReportAsync(client, message, targetType: "message");
            await AssertProblemAsync(refused, HttpStatusCode.NotFound, "not_found");
        }

        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        using var reported = await ReportAsync(bikash.Client, message, targetType: "message");
        var report = await ReportIdAsync(reported);
        Assert.Equal(1, await people.Api.Registration.CountAsync("""
            SELECT count(*) FROM wecan.reports
            WHERE id = $1 AND subject_id = $2 AND content_copy ->> 'text' = 'Something rude'
            """, report, asha.Id));
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = People();
        await AssertClosedAsync(people.Api, client => ListChatsAsync(client), ChatScope);

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        await OpenAsync(asha, bikash);
        Assert.Empty(await ItemsAsync(ListChatsAsync(stranger.Client)));
        foreach (var query in new[] { "?limit=0", "?limit=51", "?cursor=wrong" })
        {
            using var wrong = await ListChatsAsync(asha.Client, query);
            await AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
