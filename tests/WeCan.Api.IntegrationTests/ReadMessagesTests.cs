using System.Net;
using Xunit;
using static WeCan.Api.IntegrationTests.ChatApi;
using static WeCan.Api.IntegrationTests.DiscoveryProfileApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>ReadMessages: the newest, older ones, and what was missed.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class ReadMessagesTests
{
    [Fact]
    public async Task SuccessAsync()
    {
        await using var people = People();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        for (var i = 1; i <= 5; i++)
        {
            await WrittenAsync(asha.Client, chat, $"{i}");
        }

        foreach (var (query, texts, more) in new[]
                 {
                     ("?limit=2", new[] { "4", "5" }, true), ("?before=4&limit=2", ["2", "3"], true),
                     ("?before=2", ["1"], false), ("?after=0&limit=2", ["1", "2"], true),
                     ("?after=3", ["4", "5"], false), ("?after=5", [], false), ("?before=1", [], false)
                 })
        {
            using var response = await MessagesAsync(bikash.Client, chat, query);
            var page = await AccountNamesApi.OkAsync(response);
            Assert.Equal(texts, page["items"]!.AsArray().Select(item => item!["text"]!.GetValue<string>()));
            Assert.Equal(more, page["hasMore"]!.GetValue<bool>());
        }
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = People();
        await AssertClosedAsync(people.Api, client => MessagesAsync(client, Guid.NewGuid()), ChatScope);

        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        await WrittenAsync(asha.Client, chat, "Private");
        foreach (var unknown in new[] { chat, Guid.NewGuid() })
        {
            using var foreign = await MessagesAsync(stranger.Client, unknown);
            await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "not_found");
        }

        foreach (var query in new[] { "?before=3&after=1", "?before=0", "?after=-1", "?limit=0", "?limit=51", "?after=x" })
        {
            using var wrong = await MessagesAsync(asha.Client, chat, query);
            await AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "invalid_input");
        }
    }
}
