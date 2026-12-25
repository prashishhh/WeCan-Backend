using System.Net;
using System.Net.Http.Json;
using WeCan.Domain.Features.Chat;
using Xunit;
using static WeCan.Api.IntegrationTests.ChatApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>SendMessage: once, in order, only between two people who both still want it.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class SendMessageTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        var first = await WrittenAsync(asha.Client, chat, "  Namaste!\r\nFree on Saturday?  ");
        Assert.Equal((1, asha.Id, "Namaste!\nFree on Saturday?"), (first["sequence"]!.GetValue<int>(),
            first["senderId"]!.GetValue<Guid>(), first["text"]!.GetValue<string>()));
        var second = await WrittenAsync(bikash.Client, chat, "Yes!");
        Assert.Equal(2, second["sequence"]!.GetValue<int>());
        Assert.Equal(["Namaste!\nFree on Saturday?", "Yes!"], await TextsAsync(asha.Client, chat));
    }

    [Fact]
    public async Task AMessageSentAgainIsStoredOnceAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var (connection, chat) = await ConnectedAsync(asha, bikash);
        var clientId = Guid.NewGuid();
        var attempts = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => WrittenAsync(asha.Client, chat, "Hello", clientId)));
        Assert.Single(attempts.Select(message => message["messageId"]!.GetValue<Guid>()).Distinct());

        // The identifier belongs to its sender, so the other person may happen to use the same one.
        await WrittenAsync(bikash.Client, chat, "Hi", clientId);
        Assert.Equal(["Hello", "Hi"], await TextsAsync(asha.Client, chat));

        // The app did not hear that the message arrived, and the chat closed meanwhile.
        await DoneAsync(ConnectionsApi.RemoveAsync(bikash.Client, connection));
        var late = await WrittenAsync(asha.Client, chat, "Hello", clientId);
        Assert.Equal(1, late["sequence"]!.GetValue<int>());
    }

    [Fact]
    public async Task MessagesSentTogetherGetNumbersWithoutGapsAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(i => WrittenAsync(i % 2 == 0 ? asha.Client : bikash.Client, chat, $"{i}")));
        var messages = await ConnectionsApi.ItemsAsync(MessagesAsync(asha.Client, chat, "?after=0&limit=50"));
        Assert.Equal(Enumerable.Range(1, 20), messages.Select(message => message!["sequence"]!.GetValue<int>()));
    }

    [Fact]
    public async Task SixtyMessagesAMinuteAreTheMostAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        for (var i = 0; i < ChatRules.PerWindow - 2; i++)
        {
            await WrittenAsync(asha.Client, chat, $"{i}");
        }

        // Several at once cannot pass the limit either.
        var last = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => WriteAsync(asha.Client, chat, "last")));
        Assert.Equal(2, last.Count(response => response.StatusCode == HttpStatusCode.OK));
        var refused = last.First(response => response.StatusCode != HttpStatusCode.OK);
        await AssertProblemAsync(refused, HttpStatusCode.TooManyRequests, "rate_limited");
        Assert.InRange(refused.Headers.RetryAfter!.Delta!.Value, TimeSpan.FromSeconds(1), ChatRules.Window);
        Array.ForEach(last, response => response.Dispose());

        await WrittenAsync(bikash.Client, chat, "Slow down");
        people.Api.Registration.Clock.Advance(ChatRules.Window);
        await WrittenAsync(asha.Client, chat, "Sorry");
    }

    [Fact]
    public async Task ABlockAlwaysWinsAgainstAMessageAsync()
    {
        await using var people = People();
        for (var i = 0; i < 5; i++)
        {
            using var asha = await people.VisibleAsync();
            using var bikash = await people.VisibleAsync();
            var chat = await OpenAsync(asha, bikash);
            var answers = await Task.WhenAll(WriteAsync(asha.Client, chat, "Hi"), BlockAsync(bikash.Client, asha.Id));
            Assert.True(answers[0].StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict);
            Assert.Equal(HttpStatusCode.NoContent, answers[1].StatusCode);
            Array.ForEach(answers, answer => answer.Dispose());
            await AssertReadOnlyAsync(asha.Client, chat);
            await AssertReadOnlyAsync(bikash.Client, chat);

            // Unblocking restores nothing.
            await DoneAsync(UnblockAsync(bikash.Client, asha.Id));
            await AssertReadOnlyAsync(asha.Client, chat);
        }
    }

    [Fact]
    public async Task TheChatClosesWithTheConnectionAndReturnsWithTheNextOneAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var (connection, chat) = await ConnectedAsync(asha, bikash);
        await WrittenAsync(asha.Client, chat, "Before");
        await DoneAsync(ConnectionsApi.RemoveAsync(bikash.Client, connection));
        await AssertReadOnlyAsync(asha.Client, chat);
        await AssertReadOnlyAsync(bikash.Client, chat);

        Assert.Equal(chat, await OpenAsync(bikash, asha));
        await WrittenAsync(bikash.Client, chat, "After");
        Assert.Equal(["Before", "After"], await TextsAsync(asha.Client, chat));
    }

    [Fact]
    public async Task ASuspendedPersonIsNotWrittenToAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 2 WHERE id = $1", bikash.Id);
        await AssertReadOnlyAsync(asha.Client, chat);
        await people.Api.Registration.ExecuteAsync("UPDATE wecan.users SET status = 1 WHERE id = $1", bikash.Id);
        await WrittenAsync(asha.Client, chat, "Welcome back");
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = People();
        await AssertClosedAsync(people.Api, client => WriteAsync(client, Guid.NewGuid(), "Hi"), ChatScope);

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        using var foreign = await WriteAsync(stranger.Client, chat, "Hi");
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "not_found");
        foreach (var text in new[] { "  ", "a\0b", new string('a', 2001) })
        {
            using var wrong = await WriteAsync(asha.Client, chat, text);
            await AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "invalid_message");
        }

        using var unnamed = await WriteAsync(asha.Client, chat, "Hi", Guid.Empty);
        await AssertProblemAsync(unnamed, HttpStatusCode.BadRequest, "invalid_message");
        // The sender is the caller, and cannot be chosen.
        using var forged = await asha.Client.PostAsJsonAsync(new Uri($"{Conversations}/{chat}/messages", UriKind.Relative),
            new { clientMessageId = Guid.NewGuid(), text = "Hi", senderId = bikash.Id });
        await AssertProblemAsync(forged, HttpStatusCode.BadRequest, "invalid_input");
        Assert.Empty(await TextsAsync(asha.Client, chat));

        // Discovery alone does not open chats.
        using var narrow = await AccountNamesApi.ClientAsync(people.Api, asha.Email, DiscoveryProfileApi.Scope);
        using var unscoped = await WriteAsync(narrow, chat, "Hi");
        Assert.Equal(HttpStatusCode.Forbidden, unscoped.StatusCode);
    }
}
