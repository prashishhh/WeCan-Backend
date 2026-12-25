using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Chat.Conversations;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Chat;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Media;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Chat.Conversations;

/// <summary>Chats and messages on their own role, which cannot open a chat or change a message.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the caller's own turn, then the chat. A block, an
/// accepted request and a removed connection take the chat last too.
/// </remarks>
internal sealed class PostgresConversations(
    [FromKeyedServices(DependencyInjection.ChatDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : IConversations
{
    /// <summary>The kind of a conversation that belongs to an activity.</summary>
    private const short GroupKind = 2;

    // The first row says that the account may use Discovery, so an empty list and a refused account differ. The numbers
    // of a chat have no gaps, so the unread count of a private one is a subtraction. In a group, two people with a block
    // between them do not read each other's messages (requirements section 14). Somebody who was blocked keeps seeing the
    // names from that moment, so a new name does not reach them.
    private const string Read = """
        SELECT c.id, c.last_activity_at, CASE c.kind
                   WHEN 1 THEN c.last_sequence - me.last_read_sequence
                   ELSE (SELECT count(*) FROM wecan.messages m
                         WHERE m.conversation_id = c.id AND m.sequence > me.last_read_sequence
                           AND NOT coalesce(wecan.stops_seeing(@user, m.sender_id), false)) END,
               state.is_open,
               CASE WHEN state.is_open THEN state.closes_at END, met.kinds, other.user_id, coalesce(was.display_name, n.display_name),
               coalesce(was.username, u.username),
               m.id, m.sequence, m.sender_id, m.text, m.sent_at,
               CASE WHEN m.sender_id = other.user_id THEN coalesce(was.display_name, w.display_name)
                    ELSE w.display_name END, s.storage_key, c.kind, a.id, a.title
        FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
        LEFT JOIN (wecan.conversation_members me JOIN wecan.conversations c ON c.id = me.conversation_id)
          ON me.user_id = @user AND me.left_at IS NULL AND {0}
        LEFT JOIN LATERAL wecan.chat_state(c.id, @now) state ON true
        LEFT JOIN LATERAL (
            SELECT array_agg(l.kind ORDER BY l.first_at) AS kinds
            FROM (SELECT kind, min(started_at) AS first_at FROM wecan.conversation_links
                  WHERE conversation_id = c.id GROUP BY kind) l
        ) met ON true
        LEFT JOIN wecan.conversation_members other ON c.kind = 1 AND other.conversation_id = c.id AND other.user_id <> @user
        LEFT JOIN wecan.users u ON u.id = other.user_id
        LEFT JOIN wecan.user_profiles n ON n.user_id = other.user_id
        LEFT JOIN LATERAL wecan.names_before_block(other.user_id, @user) was ON true
        LEFT JOIN LATERAL (
            SELECT * FROM wecan.messages x
            WHERE x.conversation_id = c.id
              AND (c.kind = 1 OR NOT coalesce(wecan.stops_seeing(@user, x.sender_id), false))
            ORDER BY x.sequence DESC LIMIT 1
        ) m ON true
        LEFT JOIN wecan.user_profiles w ON w.user_id = m.sender_id
        LEFT JOIN wecan.activities a ON a.id = c.activity_id AND a.removed_at IS NULL
        LEFT JOIN LATERAL (SELECT * FROM wecan.shown_photos p
                           WHERE p.owner_id = other.user_id AND p.is_main OFFSET 0) s ON state.is_open
        """;

    public async Task<Page<Conversation>?> ListAsync(Guid userId, PageRequest page, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        // The page is chosen first, so the details are read only for the chats it shows.
        await using var command = ReadCommand("""
            c.id IN (
                SELECT p.id FROM wecan.conversation_members mine
                JOIN wecan.conversations p ON p.id = mine.conversation_id
                WHERE mine.user_id = @user AND mine.left_at IS NULL
                  AND (@at::timestamptz IS NULL OR (p.last_activity_at, p.id) < (@at, @after))
                ORDER BY p.last_activity_at DESC, p.id DESC
                LIMIT @limit)
            """, "ORDER BY c.last_activity_at DESC, c.id DESC", userId, now);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        return await ReadAsync(command, cancellationToken) is { } items
            ? page.ToPage(items, item => new PageCursor(item.LastActivityAt, item.Id))
            : null;
    }

    public async Task<ConversationReading> GetAsync(Guid userId, Guid conversationId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = ReadCommand("c.id = @chat", "", userId, now);
        command.Add("chat", NpgsqlDbType.Uuid, conversationId);
        return await ReadAsync(command, cancellationToken) switch
        {
            null => new ConversationReading.NotEligible(),
            [var found] => new ConversationReading.Found(found),
            _ => new ConversationReading.NotFound()
        };
    }

    public async Task<MessageReading> ReadAsync(Guid userId, Guid conversationId, MessageRange range,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(range);
        // The messages nearest to the asked place come first, whichever way the app reads.
        await using var command = dataSource.CreateCommand($"""
            SELECT me.user_id IS NOT NULL, f.id, f.sequence, f.sender_id, f.text, f.sent_at,
                   coalesce(was.display_name, n.display_name)
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.conversation_members me
              ON me.conversation_id = @chat AND me.user_id = @user AND me.left_at IS NULL
            LEFT JOIN wecan.conversations c ON c.id = me.conversation_id
            LEFT JOIN LATERAL (
                SELECT * FROM wecan.messages m
                WHERE m.conversation_id = me.conversation_id AND (@before::bigint IS NULL OR m.sequence < @before)
                  AND (@after::bigint IS NULL OR m.sequence > @after)
                  AND (c.kind = 1 OR NOT coalesce(wecan.stops_seeing(@user, m.sender_id), false))
                ORDER BY m.sequence {(range.After is null ? "DESC" : "ASC")}
                LIMIT @limit
            ) f ON true
            LEFT JOIN wecan.user_profiles n ON n.user_id = f.sender_id
            LEFT JOIN LATERAL wecan.names_before_block(f.sender_id, @user) was ON true
            ORDER BY f.sequence {(range.After is null ? "DESC" : "ASC")}
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("chat", NpgsqlDbType.Uuid, conversationId);
        command.Add("before", NpgsqlDbType.Bigint, (object?)range.Before ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Bigint, (object?)range.After ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, range.Fetch);
        List<Message>? found = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!reader.GetBoolean(0))
            {
                return new MessageReading.NotFound();
            }

            found ??= [];
            if (await ReadMessageAsync(reader, 1, cancellationToken) is { } message)
            {
                found.Add(message);
            }
        }

        return found is null ? new MessageReading.NotEligible() : new MessageReading.Found(range.ToPage(found));
    }

    public async Task<MessageSending> SendAsync(Guid userId, Guid conversationId, Guid clientMessageId,
        MessageText text, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(text);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new MessageSending.NotEligible();
        }

        // The messages of one person take turns, so several at once cannot pass the limit.
        await using (var turn = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended('messages:' || @user::text, 0))", connection, transaction))
        {
            turn.Add("user", NpgsqlDbType.Uuid, userId);
            await turn.ExecuteNonQueryAsync(cancellationToken);
        }

        if (await LockChatAsync(connection, transaction, userId, conversationId, now, cancellationToken)
            is not { } chat)
        {
            return new MessageSending.NotFound();
        }

        // Looked up before anything can refuse it: the app repeats a message when it did not hear that it arrived.
        if (await FindSentAsync(connection, transaction, userId, conversationId, clientMessageId, cancellationToken)
            is { } earlier)
        {
            return new MessageSending.Sent(earlier);
        }

        if (!chat.IsOpen)
        {
            return new MessageSending.Closed();
        }

        if (await LimitEndsAsync(connection, transaction, userId, now, cancellationToken) is { } ends)
        {
            return new MessageSending.LimitReached(ends - now);
        }

        var message = new Message(Guid.CreateVersion7(), chat.LastSequence + 1, userId, chat.MemberName, text.Value, now);
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.messages (id, conversation_id, sequence, sender_id, client_message_id, text, sent_at)
            VALUES (@id, @chat, @sequence, @user, @client, @text, @now);
            UPDATE wecan.conversations
            SET last_sequence = @sequence, last_activity_at = greatest(last_activity_at, @now) WHERE id = @chat;
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, message.Id);
            command.Add("chat", NpgsqlDbType.Uuid, conversationId);
            command.Add("sequence", NpgsqlDbType.Bigint, message.Sequence);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("client", NpgsqlDbType.Uuid, clientMessageId);
            command.Add("text", NpgsqlDbType.Text, text.Value);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await SetReadAsync(connection, transaction, userId, conversationId, chat, message.Sequence, now,
            cancellationToken);
        await PassOverAsync(connection, transaction, userId, conversationId, message.Sequence, cancellationToken);
        await NotifyOthersAsync(connection, transaction, userId, conversationId, chat.LastSequence, now,
            cancellationToken);
        await SignalAsync(connection, transaction, conversationId, onlyFor: null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new MessageSending.Sent(message);
    }

    public async Task<ConversationChange> MarkReadAsync(Guid userId, Guid conversationId, long sequence,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return ConversationChange.NotEligible;
        }

        if (await LockChatAsync(connection, transaction, userId, conversationId, now, cancellationToken)
            is not { } chat)
        {
            return ConversationChange.NotFound;
        }

        var read = Math.Min(sequence, chat.LastSequence);
        if (read > chat.LastRead)
        {
            await SetReadAsync(connection, transaction, userId, conversationId, chat, read, now, cancellationToken);
            // The other person is not told how far someone read. The caller's own devices are.
            await SignalAsync(connection, transaction, conversationId, userId, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return ConversationChange.Done;
    }

    public async Task<ConversationChange> LeaveAsync(Guid userId, Guid conversationId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return ConversationChange.NotEligible;
        }

        if (await LockChatAsync(connection, transaction, userId, conversationId, now, cancellationToken)
            is not { } chat)
        {
            await using var earlier = new NpgsqlCommand("""
                SELECT EXISTS (SELECT FROM wecan.conversation_members WHERE conversation_id = @chat AND user_id = @user)
                """, connection, transaction);
            earlier.Add("chat", NpgsqlDbType.Uuid, conversationId);
            earlier.Add("user", NpgsqlDbType.Uuid, userId);
            return (bool)(await earlier.ExecuteScalarAsync(cancellationToken))!
                ? ConversationChange.Done
                : ConversationChange.NotFound;
        }

        // The members of an activity belong in its chat while it is open. They leave the activity instead.
        if (chat is { IsGroup: true, IsOpen: true })
        {
            return ConversationChange.ActivityOpen;
        }

        // Told before leaving, so the caller's other devices are among them. What was unread no longer waits.
        await SignalAsync(connection, transaction, conversationId, onlyFor: null, cancellationToken);
        await SetReadAsync(connection, transaction, userId, conversationId, chat, chat.LastSequence, now,
            cancellationToken);
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.conversation_members SET left_at = @now WHERE conversation_id = @chat AND user_id = @user
            """, connection, transaction))
        {
            command.Add("chat", NpgsqlDbType.Uuid, conversationId);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return ConversationChange.Done;
    }

    /// <summary>A locked chat, as one of its members finds it.</summary>
    private sealed record LockedChat(long LastSequence, long LastRead, bool IsOpen, bool IsGroup, string MemberName);

    // The row is locked first and read afterwards, so everything read is what the change before left behind.
    private static async Task<LockedChat?> LockChatAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid conversationId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using (var turn = new NpgsqlCommand("""
            SELECT FROM wecan.conversations c
            WHERE c.id = @chat AND EXISTS (SELECT FROM wecan.conversation_members
                                           WHERE conversation_id = c.id AND user_id = @user)
            FOR UPDATE
            """, connection, transaction))
        {
            turn.Add("chat", NpgsqlDbType.Uuid, conversationId);
            turn.Add("user", NpgsqlDbType.Uuid, userId);
            await turn.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var command = new NpgsqlCommand("""
            SELECT c.last_sequence, me.last_read_sequence, state.is_open, c.kind, n.display_name
            FROM wecan.conversations c
            JOIN wecan.conversation_members me ON me.conversation_id = c.id AND me.user_id = @user
            JOIN wecan.user_profiles n ON n.user_id = me.user_id
            CROSS JOIN LATERAL wecan.chat_state(c.id, @now) state
            WHERE c.id = @chat AND me.left_at IS NULL
            """, connection, transaction);
        command.Add("chat", NpgsqlDbType.Uuid, conversationId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new LockedChat(reader.GetInt64(0), reader.GetInt64(1), reader.GetBoolean(2),
                reader.GetInt16(3) == GroupKind, reader.GetString(4))
            : null;
    }

    private static async Task<Message?> FindSentAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid conversationId, Guid clientMessageId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT m.id, m.sequence, m.sender_id, m.text, m.sent_at, n.display_name
            FROM wecan.messages m JOIN wecan.user_profiles n ON n.user_id = m.sender_id
            WHERE m.conversation_id = @chat AND m.sender_id = @user AND m.client_message_id = @client
            """, connection, transaction);
        command.Add("chat", NpgsqlDbType.Uuid, conversationId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("client", NpgsqlDbType.Uuid, clientMessageId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? await ReadMessageAsync(reader, 0, cancellationToken) : null;
    }

    // The limit is reached while its last allowed message is younger than the window, and ends when that one leaves it.
    private static async Task<DateTimeOffset?> LimitEndsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT sent_at + @window FROM wecan.messages WHERE sender_id = @user AND sent_at > @now - @window
            ORDER BY sent_at DESC OFFSET @before LIMIT 1
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("window", NpgsqlDbType.Interval, ChatRules.Window);
        command.Add("before", NpgsqlDbType.Integer, ChatRules.PerWindow - 1);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken)
            : null;
    }

    // A person who was behind and catches up has a notification about this chat, which is taken back.
    private static async Task SetReadAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        Guid conversationId, LockedChat chat, long read, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.conversation_members SET last_read_sequence = @read
            WHERE conversation_id = @chat AND user_id = @user
            """, connection, transaction))
        {
            command.Add("chat", NpgsqlDbType.Uuid, conversationId);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("read", NpgsqlDbType.Bigint, read);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (chat.LastRead < chat.LastSequence && read >= chat.LastSequence)
        {
            await Outbox.WithdrawAsync(connection, transaction, NotificationKind.MessageReceived, userId,
                conversationId, now, cancellationToken);
        }
    }

    // A member of a group who does not read this sender counts as having read the message, so the next one from somebody
    // else is still told to them.
    private static async Task PassOverAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid senderId, Guid conversationId, long sequence, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            UPDATE wecan.conversation_members m SET last_read_sequence = @sequence
            FROM wecan.conversations c
            WHERE c.id = m.conversation_id AND c.kind = {GroupKind} AND m.conversation_id = @chat
              AND m.user_id <> @sender AND m.left_at IS NULL AND m.last_read_sequence = @sequence - 1
              AND wecan.stops_seeing(m.user_id, @sender)
            """, connection, transaction);
        command.Add("sender", NpgsqlDbType.Uuid, senderId);
        command.Add("chat", NpgsqlDbType.Uuid, conversationId);
        command.Add("sequence", NpgsqlDbType.Bigint, sequence);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Only a member who had read everything before is told, so a chat has one notification until it is read.
    private static async Task NotifyOthersAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid senderId, Guid conversationId, long lastBefore, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.outbox_events (kind, recipient_id, actor_id, subject_id, is_withdrawal, created_at)
            SELECT @kind, user_id, @sender, conversation_id, false, @now FROM wecan.conversation_members
            WHERE conversation_id = @chat AND user_id <> @sender AND left_at IS NULL AND last_read_sequence = @before
            """, connection, transaction);
        command.Add("kind", NpgsqlDbType.Smallint, (short)NotificationKind.MessageReceived);
        command.Add("sender", NpgsqlDbType.Uuid, senderId);
        command.Add("chat", NpgsqlDbType.Uuid, conversationId);
        command.Add("before", NpgsqlDbType.Bigint, lastBefore);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task SignalAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid conversationId, Guid? onlyFor, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT wecan.signal_live('conversation', @chat, array_agg(user_id)) FROM wecan.conversation_members
            WHERE conversation_id = @chat AND left_at IS NULL AND (@only::uuid IS NULL OR user_id = @only)
            """, connection, transaction);
        command.Add("chat", NpgsqlDbType.Uuid, conversationId);
        command.Add("only", NpgsqlDbType.Uuid, (object?)onlyFor ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private NpgsqlCommand ReadCommand(string which, string order, Guid userId, DateTimeOffset now)
    {
#pragma warning disable CA2100 // Both parts are constants of this class. Every value is a parameter.
        var command = dataSource.CreateCommand(Read.Replace("{0}", which, StringComparison.Ordinal) + "\n" + order);
#pragma warning restore CA2100
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        return command;
    }

    private async Task<List<Conversation>?> ReadAsync(NpgsqlCommand command,
        CancellationToken cancellationToken)
    {
        List<Conversation>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                items.Add(new Conversation(reader.GetGuid(0),
                    await reader.IsDBNullAsync(6, cancellationToken)
                        ? null
                        : new ChatPerson(reader.GetGuid(6), reader.GetString(7), reader.GetString(8),
                            ShownPhoto.Read(reader, 15, storage)),
                    reader.GetInt16(16) == GroupKind
                        ? new ChatActivity(
                            await reader.IsDBNullAsync(17, cancellationToken) ? null : reader.GetGuid(17),
                            await reader.IsDBNullAsync(18, cancellationToken) ? null : reader.GetString(18))
                        : null,
                    await reader.IsDBNullAsync(5, cancellationToken)
                        ? []
                        : [.. (await reader.GetFieldValueAsync<short[]>(5, cancellationToken))
                            .Select(kind => (ChatLinkKind)kind)],
                    await ReadMessageAsync(reader, 9, cancellationToken), reader.GetInt64(2), reader.GetBoolean(3),
                    await reader.IsDBNullAsync(4, cancellationToken)
                        ? null
                        : await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken),
                    await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken)));
            }
        }

        return items;
    }

    // Six columns from the given one on: id, sequence, sender, text, time and the sender's name. A row without a message has no id.
    private static async Task<Message?> ReadMessageAsync(NpgsqlDataReader reader, int first,
        CancellationToken cancellationToken) => await reader.IsDBNullAsync(first, cancellationToken)
        ? null
        : new Message(reader.GetGuid(first), reader.GetInt64(first + 1),
            await reader.IsDBNullAsync(first + 2, cancellationToken) ? null : reader.GetGuid(first + 2),
            await reader.IsDBNullAsync(first + 5, cancellationToken) ? null : reader.GetString(first + 5),
            await reader.IsDBNullAsync(first + 3, cancellationToken) ? null : reader.GetString(first + 3),
            await reader.GetFieldValueAsync<DateTimeOffset>(first + 4, cancellationToken));
}
