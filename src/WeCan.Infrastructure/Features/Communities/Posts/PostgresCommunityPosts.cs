using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Communities.Posts;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Profiles.GroupPeople;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Communities.Posts;

/// <summary>Posts and replies on the role of Communities.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the caller's own turn, the author's account, the
/// community, then the post or reply.
/// </remarks>
internal sealed class PostgresCommunityPosts(
    [FromKeyedServices(DependencyInjection.CommunitiesDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : ICommunityPosts
{
    // A deleted post keeps its place while a reply to it is left. After a block, neither reads the other's texts.
    private const string Shown = """
        CASE WHEN t.text IS NULL
             THEN EXISTS (SELECT FROM wecan.community_replies r WHERE r.post_id = t.id AND r.text IS NOT NULL)
             ELSE NOT wecan.stops_seeing(@user, t.author_id) END
        """;

    // The columns that ReadPost expects.
    private static readonly string PostColumns = $"""
        t.id, t.community_id, t.text, t.created_at,
        (SELECT count(*)::int FROM wecan.community_replies r
         WHERE r.post_id = t.id AND r.text IS NOT NULL AND NOT wecan.stops_seeing(@user, r.author_id)),
        {MayDelete("t")}, writer.role, {GroupPersonSql.Columns("w.id")}
        """;

    private static readonly string PostJoins = Joins("t", "t.community_id");

    private static readonly string ReplyColumns =
        $"r.id, r.text, r.created_at, {MayDelete("r")}, writer.role, {GroupPersonSql.Columns("w.id")}";

    public Task<Outcome<Guid>> CreateAsync(Guid userId, Guid communityId, Guid clientId, string text,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        WriteAsync(new NewText(userId, communityId, PostId: null, clientId, text, RegistrationSql.Truncate(now)),
            cancellationToken);

    public Task<Outcome<Guid>> ReplyAsync(Guid userId, Guid postId, Guid clientId, string text, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        WriteAsync(new NewText(userId, CommunityId: null, postId, clientId, text, RegistrationSql.Truncate(now)),
            cancellationToken);

    public async Task<Outcome<CommunityPost>> GetAsync(Guid userId, Guid postId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand($"""
            SELECT {PostColumns}
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT t.* FROM wecan.community_posts t
                WHERE t.id = @id AND wecan.reads_community(@user, t.community_id) AND {Shown}) t ON true
            {PostJoins}
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("id", NpgsqlDbType.Uuid, postId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return new Outcome<CommunityPost>.Refused(new Refusal.NotEligible());
        }

        return await reader.IsDBNullAsync(0, cancellationToken)
            ? new Outcome<CommunityPost>.Refused(new Refusal.NotFound())
            : new Outcome<CommunityPost>.Done(ReadPost(reader, 0));
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> FindCommunitiesAsync(Guid userId,
        IReadOnlyCollection<Guid> postIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(postIds);
        await using var command = dataSource.CreateCommand("""
            SELECT t.id, t.community_id FROM wecan.community_posts t
            WHERE t.id = ANY(@ids) AND wecan.reads_community(@user, t.community_id) AND wecan.can_use_discovery(@user)
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid, postIds.ToArray());
        var communities = new Dictionary<Guid, Guid>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            communities.Add(reader.GetGuid(0), reader.GetGuid(1));
        }

        return communities;
    }

    // The first row says that the account may use Discovery and what the caller may read, so an empty list and a refusal
    // differ.
    public async Task<Outcome<Page<CommunityPost>>> ListAsync(Guid userId, Guid communityId, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand($"""
            SELECT allowed.sees, allowed.reads, {PostColumns}
            FROM (SELECT wecan.sees_community(@user, @community) AS sees,
                         wecan.reads_community(@user, @community) AS reads
                  WHERE wecan.can_use_discovery(@user)) allowed
            LEFT JOIN LATERAL (
                SELECT t.* FROM wecan.community_posts t
                WHERE t.community_id = @community AND {Shown}
                  AND (@at::timestamptz IS NULL OR (t.created_at, t.id) < (@at, @after))
                ORDER BY t.created_at DESC, t.id DESC
                LIMIT @limit) t ON allowed.reads
            {PostJoins}
            ORDER BY t.created_at DESC, t.id DESC
            """);
        command.Add("community", NpgsqlDbType.Uuid, communityId);
        return await ReadPageAsync(command, userId, page, ReadPost, item => new PageCursor(item.WrittenAt, item.Id),
            cancellationToken);
    }

    public async Task<Outcome<Page<CommunityReply>>> ListRepliesAsync(Guid userId, Guid postId, PageRequest page,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand($"""
            SELECT false, allowed.community_id IS NOT NULL, {ReplyColumns}
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN LATERAL (
                SELECT t.community_id FROM wecan.community_posts t
                WHERE t.id = @post AND wecan.reads_community(@user, t.community_id) AND {Shown}) allowed ON true
            LEFT JOIN LATERAL (
                SELECT r.* FROM wecan.community_replies r
                WHERE r.post_id = @post AND (r.text IS NULL OR NOT wecan.stops_seeing(@user, r.author_id))
                  AND (@at::timestamptz IS NULL OR (r.created_at, r.id) > (@at, @after))
                ORDER BY r.created_at, r.id
                LIMIT @limit) r ON allowed.community_id IS NOT NULL
            {Joins("r", "allowed.community_id")}
            ORDER BY r.created_at, r.id
            """);
        command.Add("post", NpgsqlDbType.Uuid, postId);
        return await ReadPageAsync(command, userId, page, ReadReply, item => new PageCursor(item.WrittenAt, item.Id),
            cancellationToken);
    }

    public Task<Refusal?> DeleteAsync(Guid userId, Guid postId, DateTimeOffset now,
        CancellationToken cancellationToken) => DeleteAsync(userId, postId, isPost: true, now, cancellationToken);

    public Task<Refusal?> DeleteReplyAsync(Guid userId, Guid replyId, DateTimeOffset now,
        CancellationToken cancellationToken) => DeleteAsync(userId, replyId, isPost: false, now, cancellationToken);

    public async Task<Refusal?> MarkReadAsync(Guid userId, Guid communityId, Guid postId,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await using var command = new NpgsqlCommand("""
            WITH seen AS (
                UPDATE wecan.community_members m SET posts_read_at = greatest(m.posts_read_at, p.created_at)
                FROM wecan.community_posts p
                WHERE p.id = @post AND p.community_id = @community
                  AND m.community_id = @community AND m.user_id = @user AND m.state = 2
                  AND wecan.sees_community(@user, @community)
                RETURNING 1
            )
            SELECT EXISTS (SELECT FROM seen),
                   wecan.sees_community(@user, @community)
                   AND NOT EXISTS (SELECT FROM wecan.community_members
                                   WHERE community_id = @community AND user_id = @user AND state = 2)
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("community", NpgsqlDbType.Uuid, communityId);
        command.Add("post", NpgsqlDbType.Uuid, postId);
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            await reader.ReadAsync(cancellationToken);
            if (!reader.GetBoolean(0))
            {
                return reader.GetBoolean(1) ? new Refusal.RoleRequired() : new Refusal.NotFound();
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<int> CleanUpAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            DELETE FROM wecan.community_posts p
            WHERE p.deleted_at <= @before
              AND NOT EXISTS (SELECT FROM wecan.community_replies r WHERE r.post_id = p.id AND r.text IS NOT NULL)
            """);
        command.Add("before", NpgsqlDbType.TimestampTz,
            RegistrationSql.Truncate(now) - CommunityRules.LeftoversKeptFor);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>A post, or a reply when it names one.</summary>
    private sealed record NewText(Guid UserId, Guid? CommunityId, Guid? PostId, Guid ClientId, string Text,
        DateTimeOffset At);

    /// <summary>Where a text belongs and who wrote it.</summary>
    private sealed record Place(Guid CommunityId, Guid? AuthorId, bool IsDeleted);

    private async Task<Outcome<Guid>> WriteAsync(NewText item, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, item.UserId, cancellationToken))
        {
            return Refused(new Refusal.NotEligible());
        }

        // The texts of one person take turns, so several at once cannot pass the limit, nor the same one be saved twice.
        await DiscoveryAccountSql.TakeTurnAsync(connection, transaction, "community texts", item.UserId,
            cancellationToken);
        var post = item.PostId is { } postId
            ? await FindAsync(connection, transaction, postId, isPost: true, cancellationToken)
            : null;
        if (post?.AuthorId is { } author)
        {
            await DiscoveryAccountSql.HoldAccountAsync(connection, transaction, author, cancellationToken);
        }

        if ((item.CommunityId ?? post?.CommunityId) is not { } communityId
            || await CommunitySql.LockAsync(connection, transaction, communityId, item.UserId, cancellationToken)
                is not { } community
            || (item.PostId is { } id && !await ReadsPostAsync(connection, transaction, item.UserId, id,
                cancellationToken)))
        {
            return Refused(new Refusal.NotFound());
        }

        if ((community.Lacks(CommunityRole.Member) ?? community.Inactive) is { } refusal)
        {
            return Refused(refusal);
        }

        if (await FindSentAsync(connection, transaction, item, cancellationToken) is { } sent)
        {
            return new Outcome<Guid>.Done(sent);
        }

        // Read again under the lock.
        if (item.PostId is { } target)
        {
            post = await FindAsync(connection, transaction, target, isPost: true, cancellationToken);
            if (post is null or { IsDeleted: true })
            {
                return Refused(new Refusal.Conflict(CommunityConflicts.PostDeleted));
            }
        }

        // Staff may have removed the photo that the person joined with.
        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, item.UserId, needsPhoto: true,
            cancellationToken);
        if (missing.Count > 0)
        {
            return Refused(new Refusal.Incomplete(missing));
        }

        if (await LimitEndsAsync(connection, transaction, item, cancellationToken) is { } ends)
        {
            return Refused(new Refusal.LimitReached(ends - item.At));
        }

        var saved = await SaveAsync(connection, transaction, item, communityId, cancellationToken);
        if (item.PostId is { } answered)
        {
            await TellAuthorAsync(connection, transaction, item.UserId, answered, item.At, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new Outcome<Guid>.Done(saved);
    }

    private static async Task<Guid> SaveAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        NewText item, Guid communityId, CancellationToken cancellationToken)
    {
        var id = Guid.CreateVersion7();
        await using var command = new NpgsqlCommand(item.PostId is null
            ? """
              INSERT INTO wecan.community_posts (id, community_id, author_id, client_id, text, created_at)
              VALUES (@id, @place, @user, @client, @text, @now)
              """
            : """
              INSERT INTO wecan.community_replies (id, post_id, author_id, client_id, text, created_at)
              VALUES (@id, @place, @user, @client, @text, @now)
              """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, id);
        command.Add("place", NpgsqlDbType.Uuid, item.PostId ?? communityId);
        command.Add("user", NpgsqlDbType.Uuid, item.UserId);
        command.Add("client", NpgsqlDbType.Uuid, item.ClientId);
        command.Add("text", NpgsqlDbType.Text, item.Text);
        command.Add("now", NpgsqlDbType.TimestampTz, item.At);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return id;
    }

    // An author who cannot read the replier or the community any more is not told. The new notification takes the place of
    // the one before, so a lively post has one.
    private static async Task TellAuthorAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        Guid postId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            INSERT INTO wecan.outbox_events (kind, recipient_id, actor_id, subject_id, is_withdrawal, created_at)
            SELECT {(short)NotificationKind.CommunityReplied}, p.author_id, CASE WHEN NOT step.withdraws THEN @user END,
                   p.id, step.withdraws, @now
            FROM wecan.community_posts p CROSS JOIN (VALUES (1, true), (2, false)) step (place, withdraws)
            WHERE p.id = @post AND p.author_id <> @user AND wecan.reads_community(p.author_id, p.community_id)
              AND NOT wecan.stops_seeing(p.author_id, @user)
            ORDER BY step.place
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("post", NpgsqlDbType.Uuid, postId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // An author may always delete their own words, also after they left. A moderator deletes only what they can read.
    private async Task<Refusal?> DeleteAsync(Guid userId, Guid id, bool isPost, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        if (await FindAsync(connection, transaction, id, isPost, cancellationToken) is not { } text)
        {
            return new Refusal.NotFound();
        }

        if (text.AuthorId is { } author)
        {
            await DiscoveryAccountSql.HoldAccountAsync(connection, transaction, author, cancellationToken);
        }

        var community = await CommunitySql.LockAsync(connection, transaction, text.CommunityId, userId,
            cancellationToken);
        if (text.AuthorId != userId)
        {
            if (community is not { Sees: true }
                || !await ReadsAsync(connection, transaction, userId, text.CommunityId, cancellationToken))
            {
                return new Refusal.NotFound();
            }

            if (community.Lacks(CommunityRole.Moderator) is { } lacking)
            {
                return lacking;
            }
        }

        await using (var command = new NpgsqlCommand(isPost
            ? """
              UPDATE wecan.community_posts SET text = NULL, deleted_at = greatest(@now, created_at)
              WHERE id = @id AND text IS NOT NULL
              """
            : """
              UPDATE wecan.community_replies SET text = NULL, deleted_at = greatest(@now, created_at)
              WHERE id = @id AND text IS NOT NULL
              """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, id);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return null;
            }
        }

        if (isPost && text.AuthorId is { } told)
        {
            await Outbox.WithdrawAsync(connection, transaction, NotificationKind.CommunityReplied, told, id, now,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    private static async Task<Place?> FindAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid id,
        bool isPost, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(isPost
            ? "SELECT community_id, author_id, text IS NULL FROM wecan.community_posts WHERE id = @id"
            : """
              SELECT p.community_id, r.author_id, r.text IS NULL FROM wecan.community_replies r
              JOIN wecan.community_posts p ON p.id = r.post_id WHERE r.id = @id
              """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new Place(reader.GetGuid(0),
                await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetGuid(1), reader.GetBoolean(2))
            : null;
    }

    private static async Task<Guid?> FindSentAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        NewText item, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(item.PostId is null
            ? "SELECT id FROM wecan.community_posts WHERE author_id = @user AND client_id = @client"
            : "SELECT id FROM wecan.community_replies WHERE author_id = @user AND client_id = @client", connection,
            transaction);
        command.Add("user", NpgsqlDbType.Uuid, item.UserId);
        command.Add("client", NpgsqlDbType.Uuid, item.ClientId);
        return await command.ExecuteScalarAsync(cancellationToken) as Guid?;
    }

    // The limit is reached while its last allowed text is younger than the window. Deleting one does not make room.
    private static async Task<DateTimeOffset?> LimitEndsAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, NewText item, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(item.PostId is null
            ? """
              SELECT created_at + @window FROM wecan.community_posts
              WHERE author_id = @user AND created_at > @now - @window ORDER BY created_at DESC OFFSET @before LIMIT 1
              """
            : """
              SELECT created_at + @window FROM wecan.community_replies
              WHERE author_id = @user AND created_at > @now - @window ORDER BY created_at DESC OFFSET @before LIMIT 1
              """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, item.UserId);
        command.Add("now", NpgsqlDbType.TimestampTz, item.At);
        command.Add("window", NpgsqlDbType.Interval, CommunityRules.Window);
        command.Add("before", NpgsqlDbType.Integer,
            (item.PostId is null ? CommunityRules.PostsPerWindow : CommunityRules.RepliesPerWindow) - 1);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? await reader.GetFieldValueAsync<DateTimeOffset>(0, cancellationToken)
            : null;
    }

    private static async Task<bool> ReadsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        Guid communityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.reads_community(@user, @community)", connection,
            transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("community", NpgsqlDbType.Uuid, communityId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<bool> ReadsPostAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid postId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT EXISTS (SELECT FROM wecan.community_posts t
                           WHERE t.id = @post AND wecan.reads_community(@user, t.community_id) AND {Shown})
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("post", NpgsqlDbType.Uuid, postId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<Outcome<Page<T>>> ReadPageAsync<T>(NpgsqlCommand command, Guid userId, PageRequest page,
        Func<NpgsqlDataReader, int, T> read, Func<T, PageCursor> cursor, CancellationToken cancellationToken)
    {
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        List<T>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!reader.GetBoolean(1))
            {
                return new Outcome<Page<T>>.Refused(
                    reader.GetBoolean(0) ? new Refusal.RoleRequired() : new Refusal.NotFound());
            }

            items ??= [];
            if (!await reader.IsDBNullAsync(2, cancellationToken))
            {
                items.Add(read(reader, 2));
            }
        }

        return items is null
            ? new Outcome<Page<T>>.Refused(new Refusal.NotEligible())
            : new Outcome<Page<T>>.Done(page.ToPage(items, cursor));
    }

    private CommunityPost ReadPost(NpgsqlDataReader reader, int start) => new(reader.GetGuid(start),
        reader.GetGuid(start + 1), ReadAuthor(reader, start + 7),
        reader.IsDBNull(start + 2) ? null : reader.GetString(start + 2),
        reader.GetFieldValue<DateTimeOffset>(start + 3), reader.GetInt32(start + 4), reader.GetBoolean(start + 5),
        ReadRole(reader, start + 6));

    private CommunityReply ReadReply(NpgsqlDataReader reader, int start) => new(reader.GetGuid(start),
        ReadAuthor(reader, start + 5), reader.IsDBNull(start + 1) ? null : reader.GetString(start + 1),
        reader.GetFieldValue<DateTimeOffset>(start + 2), reader.GetBoolean(start + 3),
        ReadRole(reader, start + 4));

    private GroupPerson? ReadAuthor(NpgsqlDataReader reader, int start) =>
        reader.IsDBNull(start) ? null : GroupPersonSql.Read(reader, start, storage);

    private static CommunityRole? ReadRole(NpgsqlDataReader reader, int column) =>
        reader.IsDBNull(column) ? null : (CommunityRole)reader.GetInt16(column);

    private static string MayDelete(string text) => $"""
        coalesce({text}.text IS NOT NULL
                 AND ({text}.author_id = @user OR (me.state = 2 AND me.role >= {(short)CommunityRole.Moderator})), false)
        """;

    // The viewer's own row, and the author of a text that is still there, with their role while they are a member.
    private static string Joins(string text, string community) => $"""
        LEFT JOIN wecan.community_members me ON me.community_id = {community} AND me.user_id = @user
        LEFT JOIN LATERAL (SELECT CASE WHEN {text}.text IS NOT NULL THEN {text}.author_id END AS id) w ON true
        LEFT JOIN wecan.community_members writer
          ON writer.community_id = {community} AND writer.user_id = w.id AND writer.state = 2
        {GroupPersonSql.Joins("w.id")}
        """;

    private static Outcome<Guid>.Refused Refused(Refusal reason) => new(reason);
}
