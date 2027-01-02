using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using WeCan.Api.Common;
using WeCan.Api.Features.Live;
using WeCan.Domain.Features.Discovery;
using Xunit;
using static WeCan.Api.IntegrationTests.ChatApi;
using static WeCan.Api.IntegrationTests.ConnectionsApi;
using static WeCan.Api.IntegrationTests.SafetyApi;

namespace WeCan.Api.IntegrationTests;

/// <summary>The live connection: who may open it, what it says, and when it falls silent.</summary>
[Collection(RegistrationDocuments.Name)]
public sealed class LiveConnectionTests
{
    /// <summary>How long a test waits for a signal that must come.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    /// <summary>The kind of the signal that only these tests send. The API has no such kind.</summary>
    private const string Marker = "marker";

    [Fact]
    public async Task BothPeopleHearOfAMessageOnAnyServerAndNeverItsTextAsync()
    {
        await using var people = Live();
        await using var second = Live();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var stranger = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        using var here = await ConnectAsync(people, asha);
        // The two servers share the signing key and the database, as they do in production.
        using var elsewhere = await ConnectAsync(second, bikash);
        using var outside = await ConnectAsync(people, stranger);

        await WrittenAsync(asha.Client, chat, "Top secret");
        foreach (var phone in new[] { here, elsewhere })
        {
            var signal = await HearAsync(phone, item => Kind(item) == "conversation");
            Assert.Equal(chat, signal["arguments"]![0]!["id"]!.GetValue<Guid>());
            Assert.DoesNotContain("secret", signal.ToJsonString(), StringComparison.Ordinal);
            Assert.DoesNotContain(asha.Id.ToString(), signal.ToJsonString(), StringComparison.Ordinal);
        }

        await people.DispatchAsync();
        await HearAsync(elsewhere, item => Kind(item) == "notifications");

        // A block is heard as a changed chat. The person outside hears first of what concerns them.
        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        await HearAsync(here, item => Kind(item) == "conversation");
        var own = await OpenAsync(asha, stranger);
        Assert.Equal(own, (await HearAsync(outside, item => Kind(item) == "conversation"))["arguments"]![0]!["id"]!
            .GetValue<Guid>());
    }

    [Fact]
    public async Task ChangesOfWeCanNowAreHeardWithoutSayingWhatAsync()
    {
        await using var people = Live();
        people.Switches.On.Add(DiscoveryFeature.Now);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var id = await NowApi.StartedAsync(asha.Client, ("minutes", 30));
        using var publisher = await ConnectAsync(people, asha);
        using var visitor = await ConnectAsync(people, bikash);
        using var declined = await ConnectAsync(people, chandra);

        var invitation = await NowApi.InvitedAsync(bikash.Client, id);
        foreach (var phone in new[] { publisher, visitor })
        {
            var signal = await HearAsync(phone, IsNow);
            Assert.Equal("""{"kind":"now","id":null}""", signal["arguments"]![0]!.ToJsonString());
        }

        // A decline stays silent for its sender. The first they hear of is the new end of the session they wait for.
        var refused = await NowApi.InvitedAsync(chandra.Client, id);
        await HearAsync(publisher, IsNow);
        await HearAsync(declined, IsNow);
        await DoneAsync(NowApi.AnswerAsync(asha.Client, refused, "decline"));
        await HearAsync(publisher, IsNow);
        using (var longer = await NowApi.ExtendAsync(asha.Client, id, 60))
        {
            Assert.Equal(HttpStatusCode.OK, longer.StatusCode);
        }

        await HearAsync(visitor, IsNow);
        await StaffApi.OwnerAsync($"SELECT wecan.signal_live('{Marker}', NULL, ARRAY[$1])", chandra.Id);
        Assert.Equal(Marker, Kind(await HearAsync(declined, item => IsNow(item) || Kind(item) == Marker)));

        // The end of a plan is heard by both.
        await HearAsync(publisher, IsNow);
        await NowApi.AcceptedAsync(asha.Client, invitation);
        await HearAsync(publisher, IsNow);
        await HearAsync(visitor, IsNow);
        await DoneAsync(NowApi.ChangeAsync(asha.Client, id, "end"));
        await HearAsync(visitor, IsNow);
    }

    [Fact]
    public async Task ADeviceThatIsSignedOutHearsNothingMoreAsync()
    {
        await using var people = Live();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        using var phone = await ConnectAsync(people, bikash);
        await people.Api.Registration.ExecuteAsync(
            "UPDATE wecan.user_sessions SET revoked_at = now() WHERE user_id = $1", bikash.Id);
        await WrittenAsync(asha.Client, chat, "Hi");
        Assert.Empty(await UntilClosedAsync(phone));
    }

    [Fact]
    public async Task WhoWasRemovedWhileOnlineHearsNothingMoreOfTheGroupAsync()
    {
        await using var people = Live();
        people.Switches.On.Add(DiscoveryFeature.Activities);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var activity = await ActivitiesApi.PublishedAsync(people, asha.Client);
        await ActivitiesApi.JoinedAsync(bikash.Client, activity);
        var group = await ActivitiesApi.ChatOfAsync(asha.Client, activity);
        var own = await OpenAsync(asha, bikash);
        using var phone = await ConnectAsync(people, bikash);

        // The removal itself is heard, so the app takes the chat away. What is written after it is not.
        await DoneAsync(ActivitiesApi.DecideAsync(asha.Client, activity, bikash.Id, "remove"));
        Assert.Equal(group, await NextChatAsync(phone));
        await WrittenAsync(asha.Client, group, "Only for the others");
        await RefusedAsync(MessagesAsync(bikash.Client, group), HttpStatusCode.NotFound, "not_found");
        await WrittenAsync(asha.Client, own, "Between the two");
        Assert.Equal(own, await NextChatAsync(phone));
    }

    [Fact]
    public async Task NothingOfAPersonBlockedAMomentAgoIsHeardAsync()
    {
        await using var people = Live();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var blocked = await OpenAsync(asha, bikash);
        var other = await OpenAsync(bikash, chandra);
        using var phone = await ConnectAsync(people, bikash);

        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        Assert.Equal(blocked, await NextChatAsync(phone));
        using var refused = await WriteAsync(asha.Client, blocked, "Still there?");
        Assert.False(refused.IsSuccessStatusCode);
        using var read = await ReadToAsync(asha.Client, blocked, 0);
        await WrittenAsync(chandra.Client, other, "Hello");
        Assert.Equal(other, await NextChatAsync(phone));
    }

    [Fact]
    public async Task WhoIsTypingIsHeardByTheOthersOnAnyServerAsync()
    {
        await using var people = Live();
        await using var second = Live();
        people.Switches.On.Add(DiscoveryFeature.Activities);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var activity = await ActivitiesApi.PublishedAsync(people, asha.Client);
        await ActivitiesApi.JoinedAsync(bikash.Client, activity);
        await ActivitiesApi.JoinedAsync(chandra.Client, activity);
        var group = await ActivitiesApi.ChatOfAsync(asha.Client, activity);
        var own = await OpenAsync(asha, bikash);
        using var typist = await ConnectAsync(people, asha);
        using var here = await ConnectAsync(people, bikash);
        using var elsewhere = await ConnectAsync(second, chandra);
        var name = (await WrittenAsync(asha.Client, own, "Hi"))["senderName"]!.GetValue<string>();

        // The second comes too early and is passed over, so the next that is heard comes after the pause.
        await TypeAsync(typist, own);
        await TypeAsync(typist, group);
        var first = await HearAsync(here, IsTyping);
        Assert.Equal((own, asha.Id, name), TypingOf(first));
        Assert.Equal(3, first["arguments"]![0]!.AsObject().Count);
        people.Api.Registration.Clock.Advance(LiveConnections.TypingPause);
        await TypeAsync(typist, own);
        Assert.Equal(own, TypingOf(await HearAsync(here, IsTyping)).Chat);
        people.Api.Registration.Clock.Advance(LiveConnections.TypingPause);
        await TypeAsync(typist, group);
        Assert.Equal((group, asha.Id, name), TypingOf(await HearAsync(elsewhere, IsTyping)));
        Assert.Equal((group, asha.Id, name), TypingOf(await HearAsync(here, IsTyping)));

        // The person who types hears nothing of it, on none of their devices.
        await StaffApi.OwnerAsync($"SELECT wecan.signal_live('{Marker}', NULL, ARRAY[$1])", asha.Id);
        Assert.False(IsTyping(await HearAsync(typist, item => IsTyping(item) || Kind(item) == Marker)));
    }

    [Fact]
    public async Task TypingReachesNobodyBlockedAndNoClosedOrForeignChatAsync()
    {
        await using var people = Live();
        people.Switches.On.Add(DiscoveryFeature.Activities);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var activity = await ActivitiesApi.PublishedAsync(people, asha.Client);
        await ActivitiesApi.JoinedAsync(bikash.Client, activity);
        await ActivitiesApi.JoinedAsync(chandra.Client, activity);
        var group = await ActivitiesApi.ChatOfAsync(asha.Client, activity);
        var blocked = await OpenAsync(asha, bikash);
        var foreign = await OpenAsync(bikash, chandra);
        var (connection, ended) = await ConnectedAsync(asha, chandra);
        using var typist = await ConnectAsync(people, asha);
        await DoneAsync(BlockAsync(bikash.Client, asha.Id));
        await DoneAsync(RemoveAsync(chandra.Client, connection));
        using var first = await ConnectAsync(people, bikash);
        using var second = await ConnectAsync(people, chandra);

        // One connection is heard in order, so whoever hears of the group first heard of nothing before it.
        foreach (var chat in new[] { blocked, foreign, ended, Guid.NewGuid(), group })
        {
            people.Api.Registration.Clock.Advance(LiveConnections.TypingPause);
            await TypeAsync(typist, chat);
        }

        Assert.Equal(group, TypingOf(await HearAsync(second, IsTyping)).Chat);
        await StaffApi.OwnerAsync($"SELECT wecan.signal_live('{Marker}', NULL, ARRAY[$1])", bikash.Id);
        Assert.False(IsTyping(await HearAsync(first, item => IsTyping(item) || Kind(item) == Marker)));
    }

    [Fact]
    public async Task ADeviceThatIsSignedOutCannotSayThatItTypesAsync()
    {
        await using var people = Live();
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        var chat = await OpenAsync(asha, bikash);
        using var typist = await ConnectAsync(people, asha);
        await people.Api.Registration.ExecuteAsync(
            "UPDATE wecan.user_sessions SET revoked_at = now() WHERE user_id = $1", asha.Id);
        await SayTypingAsync(typist, chat);
        Assert.Empty(await UntilClosedAsync(typist));
    }

    [Fact]
    public async Task ADeletedMessageIsNamedToWhoeverReadItAsync()
    {
        await using var people = Live();
        people.Switches.On.Add(DiscoveryFeature.Activities);
        using var asha = await people.VisibleAsync();
        using var bikash = await people.VisibleAsync();
        using var chandra = await people.VisibleAsync();
        var activity = await ActivitiesApi.PublishedAsync(people, asha.Client);
        await ActivitiesApi.JoinedAsync(bikash.Client, activity);
        await ActivitiesApi.JoinedAsync(chandra.Client, activity);
        var group = await ActivitiesApi.ChatOfAsync(asha.Client, activity);
        await DoneAsync(BlockAsync(chandra.Client, asha.Id));
        var message = (await WrittenAsync(asha.Client, group, "Wrong chat"))["messageId"]!.GetValue<Guid>();
        using var reader = await ConnectAsync(people, bikash);
        using var other = await ConnectAsync(people, chandra);

        await DoneAsync(DeleteAsync(asha.Client, group, message));
        Assert.Equal($$"""{"kind":"message","id":"{{message}}"}""",
            (await HearAsync(reader, IsChange))["arguments"]![0]!.ToJsonString());
        Assert.Equal("conversation", Kind(await HearAsync(other, IsChange)));
    }

    [Fact]
    public async Task TheConnectionEndsWithItsTokenAsync()
    {
        await using var people = Live();
        using var asha = await people.VisibleAsync();
        // The server closes it by the real clock, so the token is issued 15 minutes ago, all but a few seconds.
        var clock = people.Api.Registration.Clock;
        clock.Advance(DateTimeOffset.UtcNow.AddSeconds(5).AddMinutes(-15) - clock.GetUtcNow());
        using var again = await people.AgainAsync(asha);
        using var phone = await ConnectAsync(people, again);
        Assert.Empty(await UntilClosedAsync(phone));
    }

    [Fact]
    public async Task OnlyTheNewestConnectionsOfAnAccountStayAsync()
    {
        await using var people = Live();
        using var asha = await people.VisibleAsync();
        using var first = await ConnectAsync(people, asha);
        var others = new List<WebSocket>();
        for (var i = 0; i < LiveConnections.PerAccount; i++)
        {
            others.Add(await ConnectAsync(people, asha));
        }

        await UntilClosedAsync(first);
        Assert.All(others, socket => Assert.Equal(WebSocketState.Open, socket.State));
        others.ForEach(socket => socket.Dispose());
    }

    [Fact]
    public async Task DeniedAsync()
    {
        await using var people = Live();
        using var asha = await people.VisibleAsync();
        var token = asha.Client.DefaultRequestHeaders.Authorization!.Parameter!;
        await Assert.ThrowsAnyAsync<Exception>(() => OpenSocketAsync(people, token: null));
        // A token in the address is ignored, so no address that could be logged ever needs one.
        await Assert.ThrowsAnyAsync<Exception>(() => OpenSocketAsync(people, token: null, "?access_token=" + token));
        using var narrow = await AccountNamesApi.ClientAsync(people.Api, asha.Email, DiscoveryProfileApi.Scope);
        await Assert.ThrowsAnyAsync<Exception>(() =>
            OpenSocketAsync(people, narrow.DefaultRequestHeaders.Authorization!.Parameter));

        // The slower ways of connecting are off, and nothing but the hub exists beside the reviewed routes.
        using var polling = await asha.Client.GetAsync(new Uri(LiveHub.Route + "?id=1", UriKind.Relative));
        Assert.False(polling.IsSuccessStatusCode);
        var routes = people.Api.Registration.Host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>().Where(route => route.Metadata.GetMetadata<ControllerActionDescriptor>() is null)
            .ToArray();
        Assert.Equal([LiveHub.Route, LiveHub.Route + "/negotiate"],
            routes.Select(route => route.RoutePattern.RawText!).Order(StringComparer.Ordinal));
        Assert.All(routes, route =>
        {
            Assert.Contains(route.Metadata.GetOrderedMetadata<IAuthorizeData>(), item => item.Policy == Policies.UseChat);
            Assert.Equal(RateLimits.Chat, route.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
        });
    }

    /// <summary>The API with the service that passes signals on, which other test hosts leave out.</summary>
    /// <summary>An API that sends signals. SignalR ends a connection with its token by the real clock.</summary>
    private static ConnectionsApi Live()
    {
        var people = People(services => services.AddHostedService<LiveDeliveryService>());
        people.Api.Registration.Clock.FollowRealTime();
        return people;
    }

    /// <summary>The chat that the next signal about a chat names.</summary>
    private static async Task<Guid> NextChatAsync(WebSocket phone) =>
        (await HearAsync(phone, item => Kind(item) == "conversation"))["arguments"]![0]!["id"]!.GetValue<Guid>();

    /// <summary>Says that the person behind a connection is typing, and waits until the server has dealt with it.</summary>
    private static async Task TypeAsync(WebSocket phone, Guid chat)
    {
        await SayTypingAsync(phone, chat);
        var answer = await HearAsync(phone, item => item["type"]?.GetValue<int>() == 3 || IsTyping(item));
        // It has no answer but that it is over, and the person who types is not told.
        Assert.Equal("""{"type":3,"invocationId":"1","result":null}""", answer.ToJsonString());
    }

    private static Task SayTypingAsync(WebSocket phone, Guid chat) => phone.SendAsync(Encoding.UTF8.GetBytes(
            $$"""{"type":1,"invocationId":"1","target":"typing","arguments":["{{chat}}"]}""" + "\u001e"),
        WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);

    private static bool IsTyping(JsonObject message) => message["target"]?.GetValue<string>() == LiveHub.Typing;

    private static bool IsChange(JsonObject message) => Kind(message) is not (null or Marker);

    private static (Guid Chat, Guid Person, string Name) TypingOf(JsonObject message) =>
        message["arguments"]![0]! is var said
            ? (said["conversationId"]!.GetValue<Guid>(), said["userId"]!.GetValue<Guid>(),
                said["displayName"]!.GetValue<string>())
            : default;

    private static bool IsNow(JsonObject message) => Kind(message) == "now";

    private static string? Kind(JsonObject message) => message["arguments"]?[0]?["kind"]?.GetValue<string>();

    private static async Task<WebSocket> ConnectAsync(ConnectionsApi people, Member member)
    {
        var socket = await OpenSocketAsync(people, member.Client.DefaultRequestHeaders.Authorization!.Parameter);
        await socket.SendAsync(Encoding.UTF8.GetBytes("{\"protocol\":\"json\",\"version\":1}\u001e"),
            WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
        using var patience = new CancellationTokenSource(Patience);
        Assert.Empty((await ReceiveAsync(socket, patience.Token))!.Single());
        // The hub knows the connection only shortly after the handshake is answered.
        var connections = people.Api.Registration.Host.Services.GetRequiredService<LiveConnections>();
        while (connections.Of([member.Id]).Count == 0)
        {
            await Task.Delay(10, patience.Token);
        }

        await CatchUpAsync(member, socket);
        return socket;
    }

    /// <summary>
    /// Waits until everything that happened before the phone connected has reached it, such as the start of a chat. Signals
    /// arrive in order, so nothing older is left once the phone hears one that is sent now. Without this a late signal
    /// looks like news.
    /// </summary>
    private static async Task CatchUpAsync(Member member, WebSocket socket)
    {
        var heard = HearAsync(socket, item => Kind(item) == Marker);
        while (!heard.IsCompleted)
        {
            // Sent again, because the server may not listen yet.
            await StaffApi.OwnerAsync($"SELECT wecan.signal_live('{Marker}', NULL, ARRAY[$1])", member.Id);
            await Task.WhenAny(heard, Task.Delay(200));
        }

        await heard;
    }

    private static Task<WebSocket> OpenSocketAsync(ConnectionsApi people, string? token, string query = "")
    {
        var client = people.Api.Registration.Host.Server.CreateWebSocketClient();
        if (token is not null)
        {
            client.ConfigureRequest = request => request.Headers.Authorization = "Bearer " + token;
        }

        return client.ConnectAsync(new Uri("wss://localhost" + LiveHub.Route + query), CancellationToken.None);
    }

    /// <summary>Waits for the message a test expects, passing over keep-alives and others.</summary>
    private static async Task<JsonObject> HearAsync(WebSocket socket, Func<JsonObject, bool> expected)
    {
        using var patience = new CancellationTokenSource(Patience);
        while (await ReceiveAsync(socket, patience.Token) is { } messages)
        {
            if (messages.FirstOrDefault(expected) is { } found)
            {
                return found;
            }
        }

        throw new InvalidOperationException("The connection closed before the signal came.");
    }

    /// <summary>The signals that still came before the server closed the connection.</summary>
    private static async Task<List<JsonObject>> UntilClosedAsync(WebSocket socket)
    {
        var heard = new List<JsonObject>();
        using var patience = new CancellationTokenSource(Patience);
        while (await ReceiveAsync(socket, patience.Token) is { } messages)
        {
            heard.AddRange(messages.Where(message => Kind(message) is not (null or Marker)));
        }

        return heard;
    }

    private static async Task<JsonObject[]?> ReceiveAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        WebSocketReceiveResult received;
        try
        {
            received = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
        }
        catch (Exception closed) when (closed is WebSocketException or IOException)
        {
            return null;
        }

        return received.MessageType is WebSocketMessageType.Close
            ? null
            : [.. Encoding.UTF8.GetString(buffer, 0, received.Count)
                .Split('\u001e', StringSplitOptions.RemoveEmptyEntries)
                .Select(message => JsonNode.Parse(message)!.AsObject())];
    }
}
