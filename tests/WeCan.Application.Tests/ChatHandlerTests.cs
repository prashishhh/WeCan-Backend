using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Features.Chat.DeleteMessage;
using WeCan.Application.Features.Chat.GetConversation;
using WeCan.Application.Features.Chat.LeaveConversation;
using WeCan.Application.Features.Chat.ListConversations;
using WeCan.Application.Features.Chat.MarkConversationRead;
using WeCan.Application.Features.Chat.MuteConversation;
using WeCan.Application.Features.Chat.ReadMessages;
using WeCan.Application.Features.Chat.SendMessage;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Chat;
using Xunit;

namespace WeCan.Application.Tests;

public sealed class ChatHandlerTests
{
    private static readonly RegistrationFakes.Clock Clock = new();
    private static readonly Guid Chat = Guid.NewGuid();
    private static readonly CurrentCaller Caller = new(new CallerIdentity.Account(Guid.NewGuid(), Guid.NewGuid()));
    private static readonly CurrentCaller Outsider = new(new CallerIdentity.External("https://id.example.invalid", "a"));

    private sealed class CurrentCaller(CallerIdentity? identity) : ICurrentCaller
    {
        public CallerIdentity? GetIdentity() => identity;
    }

    private sealed class Conversations(MessageSending? sending = null, MessageReading? reading = null,
        ConversationReading? opening = null, ConversationChange change = ConversationChange.Done, bool eligible = true)
        : IConversations
    {
        public List<string> Calls { get; } = [];

        public Task<Page<Conversation>?> ListAsync(Guid userId, PageRequest page, DateTimeOffset now,
            CancellationToken cancellationToken) =>
            Task.FromResult(eligible ? new Page<Conversation>([], null) : null);

        public Task<ConversationReading> GetAsync(Guid userId, Guid conversationId, DateTimeOffset now,
            CancellationToken cancellationToken) => Task.FromResult(opening ?? new ConversationReading.NotFound());

        public Task<MessageReading> ReadAsync(Guid userId, Guid conversationId, MessageRange range,
            CancellationToken cancellationToken)
        {
            Calls.Add($"read {range.Before} {range.After} {range.Limit}");
            return Task.FromResult(reading ?? new MessageReading.Found(new MessagePage([], false)));
        }

        public Task<MessageSending> SendAsync(Guid userId, Guid conversationId, Guid clientMessageId, MessageText text,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls.Add("send " + text.Value);
            return Task.FromResult(sending ?? new MessageSending.Closed());
        }

        public Task<ConversationChange> MarkReadAsync(Guid userId, Guid conversationId, long sequence,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls.Add($"mark {sequence}");
            return Task.FromResult(change);
        }

        public Task<ConversationChange> LeaveAsync(Guid userId, Guid conversationId, DateTimeOffset now,
            CancellationToken cancellationToken)
        {
            Calls.Add("leave");
            return Task.FromResult(change);
        }

        public Task<ConversationChange> DeleteMessageAsync(Guid userId, Guid conversationId, Guid messageId,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls.Add("delete");
            return Task.FromResult(change);
        }

        public Task<ConversationChange> SetMutedAsync(Guid userId, Guid conversationId, bool isMuted,
            DateTimeOffset now, CancellationToken cancellationToken)
        {
            Calls.Add($"mute {isMuted}");
            return Task.FromResult(change);
        }

        public Task SignalTypingAsync(Guid userId, Guid conversationId, DateTimeOffset now,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    [Fact]
    public async Task SendingOutcomesAreMappedAsync()
    {
        foreach (var (sending, expected) in new (MessageSending, Type)[]
                 {
                     (new MessageSending.Sent(new Message(Guid.NewGuid(), 1, null, null, null, default, false)),
                         typeof(SendMessageResult.Sent)),
                     (new MessageSending.Closed(), typeof(SendMessageResult.Closed)),
                     (new MessageSending.LimitReached(TimeSpan.FromSeconds(3)), typeof(SendMessageResult.LimitReached)),
                     (new MessageSending.NotFound(), typeof(SendMessageResult.NotFound)),
                     (new MessageSending.NotEligible(), typeof(SendMessageResult.NotEligible))
                 })
        {
            Assert.IsType(expected, await SendAsync(new Conversations(sending), " Hi "));
        }
    }

    [Fact]
    public async Task AWrongMessageIsNotSentAsync()
    {
        var conversations = new Conversations();
        Assert.IsType<SendMessageResult.Forbidden>(await SendAsync(conversations, "Hi", caller: Outsider));
        Assert.IsType<SendMessageResult.Invalid>(await SendAsync(conversations, "  "));
        Assert.IsType<SendMessageResult.Invalid>(await SendAsync(conversations, "Hi", Guid.Empty));
        Assert.Empty(conversations.Calls);
        await SendAsync(conversations, " Hi ");
        Assert.Equal(["send Hi"], conversations.Calls);
    }

    [Theory]
    [InlineData(null, null, null, "read   20")]
    [InlineData(1L, null, 50, "read 1  50")]
    [InlineData(null, 0L, 1, "read  0 1")]
    [InlineData(2L, 1L, null, null)]
    [InlineData(0L, null, null, null)]
    [InlineData(null, -1L, null, null)]
    [InlineData(null, null, 0, null)]
    [InlineData(null, null, 51, null)]
    public async Task ReadingChecksThePlaceAsync(long? before, long? after, int? limit, string? call)
    {
        var conversations = new Conversations();
        var result = await new ReadMessagesHandler(Caller, conversations)
            .HandleAsync(Chat, before, after, limit, CancellationToken.None);
        Assert.Equal(call is null, result is ReadMessagesResult.Invalid);
        Assert.Equal(call is null ? [] : [call], conversations.Calls);
    }

    [Fact]
    public void APartKeepsTheOrderInWhichItWasWritten()
    {
        static Message At(long sequence) => new(Guid.NewGuid(), sequence, null, null, null, default, false);
        var older = MessageRange.TryCreate(5, null, 2)!.ToPage([At(4), At(3), At(2)]);
        Assert.Equal([3, 4], older.Messages.Select(message => message.Sequence));
        Assert.True(older.HasMore);
        var newer = MessageRange.TryCreate(null, 5, 2)!.ToPage([At(6), At(7)]);
        Assert.Equal([6, 7], newer.Messages.Select(message => message.Sequence));
        Assert.False(newer.HasMore);
    }

    [Fact]
    public async Task ReadingOutcomesAreMappedAsync()
    {
        static Task<ReadMessagesResult> ReadAsync(MessageReading? reading, CurrentCaller? caller = null) =>
            new ReadMessagesHandler(caller ?? Caller, new Conversations(reading: reading))
                .HandleAsync(Chat, null, null, null, CancellationToken.None);
        Assert.IsType<ReadMessagesResult.Found>(await ReadAsync(null));
        Assert.IsType<ReadMessagesResult.NotFound>(await ReadAsync(new MessageReading.NotFound()));
        Assert.IsType<ReadMessagesResult.NotEligible>(await ReadAsync(new MessageReading.NotEligible()));
        Assert.IsType<ReadMessagesResult.Forbidden>(await ReadAsync(null, Outsider));

        static Task<GetConversationResult> GetAsync(ConversationReading opening, CurrentCaller? caller = null) =>
            new GetConversationHandler(caller ?? Caller, new Conversations(opening: opening), Clock)
                .HandleAsync(Chat, CancellationToken.None);
        var found = new ConversationReading.Found(new Conversation(Chat, null, null, [ChatLinkKind.Connection], null, 0,
            true, null, default, false));
        Assert.Equal(["connection"],
            Assert.IsType<GetConversationResult.Found>(await GetAsync(found)).Conversation.MetThrough);
        Assert.IsType<GetConversationResult.NotFound>(await GetAsync(new ConversationReading.NotFound()));
        Assert.IsType<GetConversationResult.NotEligible>(await GetAsync(new ConversationReading.NotEligible()));
        Assert.IsType<GetConversationResult.Forbidden>(await GetAsync(found, Outsider));

        static Task<ListConversationsResult> ListAsync(CurrentCaller caller, bool eligible = true, int? limit = null) =>
            new ListConversationsHandler(caller, new Conversations(eligible: eligible), Clock)
                .HandleAsync(null, limit, CancellationToken.None);
        Assert.IsType<ListConversationsResult.Found>(await ListAsync(Caller));
        Assert.IsType<ListConversationsResult.Invalid>(await ListAsync(Caller, limit: 0));
        Assert.IsType<ListConversationsResult.NotEligible>(await ListAsync(Caller, eligible: false));
        Assert.IsType<ListConversationsResult.Forbidden>(await ListAsync(Outsider));
    }

    [Theory]
    [InlineData(ConversationChange.Done, "Marked", "Left", "Deleted", "Saved")]
    [InlineData(ConversationChange.NotFound, "NotFound", "NotFound", "NotFound", "NotFound")]
    [InlineData(ConversationChange.NotEligible, "NotEligible", "NotEligible", "NotEligible", "NotEligible")]
    public async Task ChangesAreMappedAsync(ConversationChange change, string marked, string left, string deleted,
        string muted)
    {
        var conversations = new Conversations(change: change);
        Assert.Equal(marked, (await MarkAsync(Caller, conversations, 1)).GetType().Name);
        Assert.Equal(left, (await LeaveAsync(Caller, conversations)).GetType().Name);
        Assert.Equal(deleted, (await DeleteAsync(Caller, conversations)).GetType().Name);
        Assert.Equal(muted, (await MuteAsync(Caller, conversations)).GetType().Name);
        Assert.Equal(["mark 1", "leave", "delete", "mute True"], conversations.Calls);
    }

    [Fact]
    public async Task AWrongChangeIsNotMadeAsync()
    {
        var conversations = new Conversations();
        Assert.IsType<MarkConversationReadResult.Invalid>(await MarkAsync(Caller, conversations, 0));
        Assert.IsType<MarkConversationReadResult.Forbidden>(await MarkAsync(Outsider, conversations, 1));
        Assert.IsType<LeaveConversationResult.Forbidden>(await LeaveAsync(Outsider, conversations));
        Assert.IsType<DeleteMessageResult.Forbidden>(await DeleteAsync(Outsider, conversations));
        Assert.IsType<MuteConversationResult.Forbidden>(await MuteAsync(Outsider, conversations));
        Assert.Empty(conversations.Calls);
    }

    private static Task<SendMessageResult> SendAsync(Conversations conversations, string? text, Guid? clientId = null,
        CurrentCaller? caller = null) => new SendMessageHandler(caller ?? Caller, conversations, Clock)
            .HandleAsync(Chat, clientId ?? Guid.NewGuid(), text, CancellationToken.None);

    private static Task<MarkConversationReadResult> MarkAsync(CurrentCaller caller, Conversations conversations,
        long sequence) => new MarkConversationReadHandler(caller, conversations, Clock)
            .HandleAsync(Chat, sequence, CancellationToken.None);

    private static Task<LeaveConversationResult> LeaveAsync(CurrentCaller caller, Conversations conversations) =>
        new LeaveConversationHandler(caller, conversations, Clock).HandleAsync(Chat, CancellationToken.None);

    private static Task<DeleteMessageResult> DeleteAsync(CurrentCaller caller, Conversations conversations) =>
        new DeleteMessageHandler(caller, conversations, Clock)
            .HandleAsync(Chat, Guid.NewGuid(), CancellationToken.None);

    private static Task<MuteConversationResult> MuteAsync(CurrentCaller caller, Conversations conversations) =>
        new MuteConversationHandler(caller, conversations, Clock)
            .HandleAsync(Chat, isMuted: true, CancellationToken.None);
}
