using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static WeCan.Api.IntegrationTests.ConnectionsApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>Calls that write, read and leave chats.</summary>
internal static class ChatApi
{
    public const string Conversations = "/api/v1/conversations";
    public const string ChatScope = "discovery:use chat:use offline_access";

    /// <summary>The API with people who may also chat.</summary>
    public static ConnectionsApi People(Action<IServiceCollection>? more = null) => new(ChatScope, more);

    /// <summary>Connects two people and returns their chat.</summary>
    public static async Task<Guid> OpenAsync(Member one, Member other) => (await ConnectedAsync(one, other)).Chat;

    /// <summary>Connects two people and returns their connection and chat.</summary>
    public static async Task<(Guid Connection, Guid Chat)> ConnectedAsync(Member one, Member other)
    {
        var id = await SentAsync(one.Client, other.Id);
        using var accepted = await CloseAsync(other.Client, id, "accept");
        return (id, (await AccountNamesApi.OkAsync(accepted))["conversationId"]!.GetValue<Guid>());
    }

    public static Task<HttpResponseMessage> WriteAsync(HttpClient client, Guid chat, string text,
        Guid? clientMessageId = null) => client.PostAsJsonAsync(At(chat, "/messages"),
            new { clientMessageId = clientMessageId ?? Guid.NewGuid(), text });

    /// <summary>Sends a message that is accepted, and returns it.</summary>
    public static async Task<JsonObject> WrittenAsync(HttpClient client, Guid chat, string text,
        Guid? clientMessageId = null)
    {
        using var response = await WriteAsync(client, chat, text, clientMessageId);
        return await AccountNamesApi.OkAsync(response);
    }

    public static Task<HttpResponseMessage> MessagesAsync(HttpClient client, Guid chat, string query = "") =>
        client.GetAsync(At(chat, "/messages" + query));

    /// <summary>The texts of a part of a chat.</summary>
    public static async Task<IReadOnlyList<string?>> TextsAsync(HttpClient client, Guid chat, string query = "") =>
        [.. (await ItemsAsync(MessagesAsync(client, chat, query))).Select(item => item!["text"]?.GetValue<string>())];

    public static Task<HttpResponseMessage> ListChatsAsync(HttpClient client, string query = "") =>
        client.GetAsync(new Uri(Conversations + query, UriKind.Relative));

    public static Task<HttpResponseMessage> GetAsync(HttpClient client, Guid chat) => client.GetAsync(At(chat));

    /// <summary>A chat that the person can open.</summary>
    public static async Task<JsonObject> ChatAsync(HttpClient client, Guid chat)
    {
        using var response = await GetAsync(client, chat);
        return await AccountNamesApi.OkAsync(response);
    }

    public static Task<HttpResponseMessage> ReadToAsync(HttpClient client, Guid chat, long sequence) =>
        client.PutAsJsonAsync(At(chat, "/read"), new { sequence });

    public static Task<HttpResponseMessage> DeleteAsync(HttpClient client, Guid chat, Guid message) =>
        client.DeleteAsync(At(chat, $"/messages/{message}"));

    public static Task<HttpResponseMessage> MuteAsync(HttpClient client, Guid chat, bool muted = true) =>
        client.PutAsJsonAsync(At(chat, "/mute"), new { muted });

    public static Task<HttpResponseMessage> LeaveAsync(HttpClient client, Guid chat) =>
        client.PostAsync(At(chat, "/leave"), content: null);

    /// <summary>Asserts that a chat is closed for a person: it can be read and not written to.</summary>
    public static async Task AssertReadOnlyAsync(HttpClient client, Guid chat)
    {
        Assert.False((await ChatAsync(client, chat))["canSend"]!.GetValue<bool>());
        using var refused = await WriteAsync(client, chat, "Hello?");
        await DiscoveryProfileApi.AssertProblemAsync(refused, HttpStatusCode.Conflict, "conversation_closed");
    }

    private static Uri At(Guid chat, string rest = "") => new($"{Conversations}/{chat}{rest}", UriKind.Relative);
}
