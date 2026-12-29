using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Media;
using WeCan.Infrastructure.Features.Media.Covers;
using WeCan.Infrastructure.Features.Profiles.ChoiceLists;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Communities;

/// <summary>The parts of the queries that communities and their members share.</summary>
internal static class CommunitySql
{
    /// <summary>Whether <c>@user</c> may see the community <c>c</c>. The database keeps the rule for every feature.</summary>
    public const string Visible = "wecan.sees_community(@user, c.id)";

    /// <summary>The columns <see cref="ReadCard"/> expects, from <see cref="CardJoins"/>.</summary>
    public static readonly string CardColumns = $"""
        c.id, c.name, k.code, k.name_en, k.name_ne, c.scope, c.visibility, c.joining, c.state,
        {MembersOf("c.id")},
        me.state, me.role, c.opened_at, {AreaRow.Columns.Replace("a.", "z.", StringComparison.Ordinal)},
        {NewPostsOf("c.id")},
        ({CoverSql.ShownOf("c.id")})
        """;

    /// <summary>How many members a community has, with the owner.</summary>
    public static string MembersOf(string id) =>
        $"(SELECT count(*)::int FROM wecan.community_members g WHERE g.community_id = {id} AND g.state = 2)";

    /// <summary>
    /// How many posts of others <c>@user</c> has not seen, or null for anybody but a member. <c>me</c> is the row about
    /// them.
    /// </summary>
    public static string NewPostsOf(string id) => $"""
        CASE WHEN me.state = 2 THEN (
            SELECT count(*)::int FROM (
                SELECT FROM wecan.community_posts p
                WHERE p.community_id = {id} AND p.created_at > greatest(me.joined_at, me.posts_read_at)
                  AND p.text IS NOT NULL AND p.author_id <> @user AND NOT wecan.stops_seeing(@user, p.author_id)
                LIMIT {CommunityRules.NewPostsCounted}) fresh) END
        """;

    /// <summary>How many columns a card has.</summary>
    public const int CardWidth = 23;

    /// <summary>The joins of a card, after a community <c>c</c>.</summary>
    public const string CardJoins = """
        LEFT JOIN wecan.community_members me ON me.community_id = c.id AND me.user_id = @user
        LEFT JOIN wecan.activity_categories k ON k.code = c.category_code
        LEFT JOIN wecan.area_choices z ON z.code = c.area_code
        """;

    /// <summary>Reads a card whose columns start at the first one.</summary>
    public static CommunityCard ReadCard(NpgsqlDataReader reader, IPhotoStorage storage)
    {
        CommunityMemberState? mine = reader.IsDBNull(10) ? null : (CommunityMemberState)reader.GetInt16(10);
        return new CommunityCard(reader.GetGuid(0), reader.GetString(1),
            new Choice(reader.GetString(2), reader.GetString(3), reader.GetString(4)),
            (CommunityScope)reader.GetInt16(5), reader.IsDBNull(13) ? null : AreaRow.Read(reader, 13),
            (CommunityVisibility)reader.GetInt16(6), (CommunityJoining)reader.GetInt16(7),
            (CommunityState)reader.GetInt16(8), reader.GetInt32(9), mine,
            mine is CommunityMemberState.Accepted ? (CommunityRole)reader.GetInt16(11) : null,
            reader.IsDBNull(12) ? null : reader.GetFieldValue<DateTimeOffset>(12),
            reader.IsDBNull(21) ? null : reader.GetInt32(21), ShownPhoto.Read(reader, CardWidth - 1, storage));
    }

    /// <summary>The stored row about one person.</summary>
    public sealed record MemberRow(CommunityMemberState State, CommunityRole Role, DateTimeOffset? InvitedAt,
        DateTimeOffset? ClosedAt, bool NeedsApproval)
    {
        /// <summary>Whether the person is a member with at least this role.</summary>
        public bool Has(CommunityRole role) => State is CommunityMemberState.Accepted && Role >= role;
    }

    /// <summary>A community under a lock that lets its changes take turns, as the caller stands to it.</summary>
    /// <param name="State">Its state.</param>
    /// <param name="Joining">How people become members.</param>
    /// <param name="Sees">Whether the caller may see it.</param>
    /// <param name="Me">The row about the caller, or null.</param>
    public sealed record LockedCommunity(CommunityState State, CommunityJoining Joining, bool Sees, MemberRow? Me)
    {
        /// <summary>
        /// Why the caller may not do what needs this role, or null when they may. Only those who see the community learn
        /// that they lack a role.
        /// </summary>
        public Refusal? Lacks(CommunityRole role) => Me?.Has(role) == true ? null
            : Sees ? new Refusal.RoleRequired()
            : new Refusal.NotFound();

        /// <summary>Why nothing changes in the community now, or null while it is active.</summary>
        public Refusal? Inactive => State switch
        {
            CommunityState.Active => null,
            CommunityState.Draft or CommunityState.Waiting => new Refusal.Conflict(CommunityConflicts.NotOpen),
            CommunityState.ReadOnly => new Refusal.Conflict(CommunityConflicts.ReadOnly),
            _ => new Refusal.Conflict(CommunityConflicts.Closed)
        };
    }

    /// <summary>Locks a community and reads it again under the lock. Returns null when there is none.</summary>
    public static async Task<LockedCommunity?> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid communityId, Guid userId, CancellationToken cancellationToken)
    {
        await using (var turn = new NpgsqlCommand("SELECT FROM wecan.communities WHERE id = @id FOR UPDATE", connection,
            transaction))
        {
            turn.Add("id", NpgsqlDbType.Uuid, communityId);
            await turn.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var command = new NpgsqlCommand($"""
            SELECT c.state, c.joining, {Visible}, me.state, me.role, me.invited_at, me.closed_at, me.needs_approval
            FROM wecan.communities c
            LEFT JOIN wecan.community_members me ON me.community_id = c.id AND me.user_id = @user
            WHERE c.id = @id
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, communityId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new LockedCommunity((CommunityState)reader.GetInt16(0), (CommunityJoining)reader.GetInt16(1),
                !await reader.IsDBNullAsync(2, cancellationToken) && reader.GetBoolean(2),
                await reader.IsDBNullAsync(3, cancellationToken) ? null : ReadMember(reader, 3))
            : null;
    }

    /// <summary>The row about one person of a locked community, or null.</summary>
    public static async Task<MemberRow?> FindMemberAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid communityId, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT state, role, invited_at, closed_at, needs_approval FROM wecan.community_members
            WHERE community_id = @id AND user_id = @user
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, communityId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadMember(reader, 0) : null;
    }

    /// <summary>
    /// Keeps the accounts of those who are told something from changing, in one order, before the community is locked:
    /// the people who answer requests, and those who wait or are invited.
    /// </summary>
    public static async Task HoldPeopleAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid communityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT wecan.hold_account(p.user_id)
            FROM (SELECT user_id FROM wecan.community_members
                  WHERE community_id = @id AND (role >= 3 OR state IN (1, 7)) ORDER BY user_id) p
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, communityId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Closes a community with everything that waits in it.</summary>
    public static Task CloseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid communityId,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        CallAsync(connection, transaction, "SELECT wecan.close_community(@id, @now)", communityId, now,
            cancellationToken);

    /// <summary>Takes the notification about waiting requests back once nobody waits.</summary>
    public static Task SettleRequestsAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid communityId, DateTimeOffset now, CancellationToken cancellationToken) =>
        CallAsync(connection, transaction, "SELECT wecan.settle_community_requests(@id, @now)", communityId, now,
            cancellationToken);

    /// <summary>
    /// Tells everyone who answers requests that somebody waits, unless they know already because another one does.
    /// </summary>
    public static async Task TellRequestAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid communityId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            INSERT INTO wecan.outbox_events (kind, recipient_id, subject_id, is_withdrawal, created_at)
            SELECT {(short)NotificationKind.CommunityRequested}, user_id, @id, false, @now
            FROM wecan.community_members
            WHERE community_id = @id AND state = 2 AND role >= 3
              AND (SELECT count(*) FROM wecan.community_members WHERE community_id = @id AND state = 1) = 1
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, communityId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static MemberRow ReadMember(NpgsqlDataReader reader, int start) => new(
        (CommunityMemberState)reader.GetInt16(start), (CommunityRole)reader.GetInt16(start + 1),
        reader.IsDBNull(start + 2) ? null : reader.GetFieldValue<DateTimeOffset>(start + 2),
        reader.IsDBNull(start + 3) ? null : reader.GetFieldValue<DateTimeOffset>(start + 3),
        reader.GetBoolean(start + 4));

    private static async Task CallAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string call,
        Guid communityId, DateTimeOffset now, CancellationToken cancellationToken)
    {
#pragma warning disable CA2100 // The statement is one of the two constants above. Every value is a parameter.
        await using var command = new NpgsqlCommand(call, connection, transaction);
#pragma warning restore CA2100
        command.Add("id", NpgsqlDbType.Uuid, communityId);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
