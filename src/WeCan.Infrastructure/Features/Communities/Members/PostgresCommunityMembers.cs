using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Communities.Communities;
using WeCan.Application.Features.Communities.Members;
using WeCan.Application.Features.Media.Storage;
using WeCan.Application.Outcomes;
using WeCan.Application.Paging;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Communities.Members;

/// <summary>The people of a community, on the role of Communities.</summary>
/// <remarks>
/// Locks are always taken in the same order: the caller's account, the other accounts, the pair, the community, then its
/// members.
/// </remarks>
internal sealed class PostgresCommunityMembers(
    [FromKeyedServices(DependencyInjection.CommunitiesDatabase)] NpgsqlDataSource dataSource, IPhotoStorage storage)
    : ICommunityMembers
{
    public async Task<Outcome<CommunityMemberState>> JoinAsync(Guid userId, Guid communityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return Refused(new Refusal.NotEligible());
        }

        var missing = await ProfileSetupSql.MissingAsync(connection, transaction, userId, needsPhoto: true,
            cancellationToken);
        if (missing.Count > 0)
        {
            return Refused(new Refusal.Incomplete(missing));
        }

        await CommunitySql.HoldPeopleAsync(connection, transaction, communityId, cancellationToken);
        if (await CommunitySql.LockAsync(connection, transaction, communityId, userId, cancellationToken)
            is not { Sees: true } community)
        {
            return Refused(new Refusal.NotFound());
        }

        var me = community.Me;
        if (me?.State is CommunityMemberState.Accepted)
        {
            return new Outcome<CommunityMemberState>.Done(CommunityMemberState.Accepted);
        }

        if (community.Inactive is { } inactive)
        {
            return Refused(inactive);
        }

        if (me?.State is CommunityMemberState.Declined && me.ClosedAt > now - CommunityRules.AskAgainAfter)
        {
            return Refused(new Refusal.Conflict(CommunityConflicts.RequestClosed));
        }

        // An invitation is an admin's answer already. A person who was removed once never comes back without one.
        var state = me?.State is CommunityMemberState.Invited
            || (community.Joining is CommunityJoining.Open && me?.NeedsApproval != true)
                ? CommunityMemberState.Accepted
                : CommunityMemberState.Pending;
        if (state != me?.State)
        {
            await EnterAsync(connection, transaction, communityId, userId, state, now, cancellationToken);
            if (state is CommunityMemberState.Pending)
            {
                await CommunitySql.TellRequestAsync(connection, transaction, communityId, now, cancellationToken);
            }

            await EndWaitingAsync(connection, transaction, communityId, userId, me?.State, now, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return new Outcome<CommunityMemberState>.Done(state);
    }

    public async Task<Refusal?> LeaveAsync(Guid userId, Guid communityId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await CommunitySql.HoldPeopleAsync(connection, transaction, communityId, cancellationToken);
        if (await CommunitySql.LockAsync(connection, transaction, communityId, userId, cancellationToken)
            is not { Me: { } me } community)
        {
            return new Refusal.NotFound();
        }

        switch (me.State)
        {
            case CommunityMemberState.Left:
                return null;
            case CommunityMemberState.Accepted when me.Role is CommunityRole.Owner:
                if (community.State is CommunityState.Closed)
                {
                    return null;
                }

                if (await HasOthersAsync(connection, transaction, communityId, userId, cancellationToken))
                {
                    return new Refusal.Conflict(CommunityConflicts.OwnerMustTransfer);
                }

                await CommunitySql.CloseAsync(connection, transaction, communityId, now, cancellationToken);
                break;
            case CommunityMemberState.Accepted or CommunityMemberState.Pending or CommunityMemberState.Invited:
                await ExitAsync(connection, transaction, communityId, userId, me.State, CommunityMemberState.Left, now,
                    cancellationToken);
                break;
            default:
                return new Refusal.NotFound();
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Refusal?> InviteAsync(Guid userId, Guid communityId, Guid otherId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        // Both accounts are locked, so nobody becomes a member or owner while their account ends.
        var mayUse = await DiscoveryAccountSql.LockAsync(connection, transaction, otherId, cancellationToken);
        await DiscoveryAccountSql.LockPairAsync(connection, transaction, userId, otherId, cancellationToken);
        await CommunitySql.HoldPeopleAsync(connection, transaction, communityId, cancellationToken);
        if (await CommunitySql.LockAsync(connection, transaction, communityId, userId, cancellationToken)
            is not { } community)
        {
            return new Refusal.NotFound();
        }

        if ((community.Lacks(CommunityRole.Admin) ?? community.Inactive) is { } refusal)
        {
            return refusal;
        }

        if (!mayUse || !await AreConnectedAsync(connection, transaction, userId, otherId, cancellationToken))
        {
            return new Refusal.NotFound();
        }

        var member = await CommunitySql.FindMemberAsync(connection, transaction, communityId, otherId,
            cancellationToken);
        switch (member?.State)
        {
            case CommunityMemberState.Invited:
                return null;
            case CommunityMemberState.Accepted:
                return new Refusal.Conflict(CommunityConflicts.AlreadyMember);
            case CommunityMemberState.Pending:
                return new Refusal.Conflict(CommunityConflicts.RequestWaiting);
            // A refused invitation is respected for a while.
            case CommunityMemberState.Left when member.InvitedAt > now - CommunityRules.AskAgainAfter:
                return new Refusal.Conflict(CommunityConflicts.AlreadyInvited);
        }

        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.community_members (community_id, user_id, state, created_at, invited_at, invited_by)
            VALUES (@community, @user, @state, @now, @now, @by)
            ON CONFLICT (community_id, user_id) DO UPDATE
            SET state = @state, created_at = @now, invited_at = @now, invited_by = @by, joined_at = NULL,
                role_at = NULL, closed_at = NULL, needs_approval = false
            """, connection, transaction))
        {
            command.Add("community", NpgsqlDbType.Uuid, communityId);
            command.Add("user", NpgsqlDbType.Uuid, otherId);
            command.Add("by", NpgsqlDbType.Uuid, userId);
            command.Add("state", NpgsqlDbType.Smallint, (short)CommunityMemberState.Invited);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await Outbox.AddAsync(connection, transaction, NotificationKind.CommunityInvited, otherId, userId, communityId,
            now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Refusal?> AnswerAsync(Guid userId, Guid communityId, Guid otherId, bool accept,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        // Both accounts are locked, so nobody becomes a member while their account ends.
        await DiscoveryAccountSql.LockAsync(connection, transaction, otherId, cancellationToken);
        await CommunitySql.HoldPeopleAsync(connection, transaction, communityId, cancellationToken);
        if (await CommunitySql.LockAsync(connection, transaction, communityId, userId, cancellationToken)
            is not { } community)
        {
            return new Refusal.NotFound();
        }

        if ((community.Lacks(CommunityRole.Admin) ?? community.Inactive) is { } refusal)
        {
            return refusal;
        }

        var member = await CommunitySql.FindMemberAsync(connection, transaction, communityId, otherId,
            cancellationToken);
        var wanted = accept ? CommunityMemberState.Accepted : CommunityMemberState.Declined;
        if (member is null)
        {
            return new Refusal.NotFound();
        }

        if (member.State == wanted)
        {
            return null;
        }

        if (member.State is not CommunityMemberState.Pending)
        {
            return new Refusal.Conflict(CommunityConflicts.RequestClosed);
        }

        if (accept)
        {
            await EnterAsync(connection, transaction, communityId, otherId, wanted, now, cancellationToken);
            await EndWaitingAsync(connection, transaction, communityId, otherId, member.State, now, cancellationToken);
            await Outbox.AddAsync(connection, transaction, NotificationKind.CommunityAccepted, otherId, actorId: null,
                communityId, now, cancellationToken);
        }
        else
        {
            await ExitAsync(connection, transaction, communityId, otherId, member.State, wanted, now,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Refusal?> RemoveAsync(Guid userId, Guid communityId, Guid otherId, bool ban, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await DiscoveryAccountSql.HoldAccountAsync(connection, transaction, otherId, cancellationToken);
        await CommunitySql.HoldPeopleAsync(connection, transaction, communityId, cancellationToken);
        if (await CommunitySql.LockAsync(connection, transaction, communityId, userId, cancellationToken)
            is not { } community)
        {
            return new Refusal.NotFound();
        }

        if ((community.Lacks(CommunityRole.Admin) ?? community.Inactive) is { } refusal)
        {
            return refusal;
        }

        if (await CommunitySql.FindMemberAsync(connection, transaction, communityId, otherId, cancellationToken)
            is not { } member)
        {
            return new Refusal.NotFound();
        }

        if (!CommunityRules.MayRemove(community.Me!.Role, member.Role))
        {
            return new Refusal.RoleRequired();
        }

        var wanted = ban ? CommunityMemberState.Banned : CommunityMemberState.Removed;
        if (member.State == wanted)
        {
            return null;
        }

        // Without a ban, only somebody who takes part or is invited can be taken out.
        if (!ban && member.State is not (CommunityMemberState.Accepted or CommunityMemberState.Invited))
        {
            return new Refusal.Conflict(CommunityConflicts.RequestClosed);
        }

        await ExitAsync(connection, transaction, communityId, otherId, member.State, wanted, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Refusal?> ChangeRoleAsync(Guid userId, Guid communityId, Guid otherId, CommunityRole role,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await DiscoveryAccountSql.HoldAccountAsync(connection, transaction, otherId, cancellationToken);
        if (await CommunitySql.LockAsync(connection, transaction, communityId, userId, cancellationToken)
            is not { } community)
        {
            return new Refusal.NotFound();
        }

        if ((community.Lacks(CommunityRole.Owner) ?? community.Inactive) is { } refusal)
        {
            return refusal;
        }

        if (await CommunitySql.FindMemberAsync(connection, transaction, communityId, otherId, cancellationToken)
            is not { State: CommunityMemberState.Accepted } member)
        {
            return new Refusal.NotFound();
        }

        // The owner's own role changes only when the community is handed over.
        if (member.Role is CommunityRole.Owner)
        {
            return new Refusal.Conflict(CommunityConflicts.OwnerMustTransfer);
        }

        if (member.Role == role)
        {
            return null;
        }

        await SetRoleAsync(connection, transaction, communityId, otherId, role, now, cancellationToken);
        if (CommunityRules.Manages(member.Role))
        {
            await Outbox.WithdrawAsync(connection, transaction, NotificationKind.CommunityRequested, otherId,
                communityId, now, cancellationToken);
        }

        await TellRoleAsync(connection, transaction, communityId, otherId, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task<Refusal?> TransferAsync(Guid userId, Guid communityId, Guid otherId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        // Both accounts are locked, so nobody becomes the owner while their account ends.
        var mayUse = await DiscoveryAccountSql.LockAsync(connection, transaction, otherId, cancellationToken);
        if (await CommunitySql.LockAsync(connection, transaction, communityId, userId, cancellationToken)
            is not { } community)
        {
            return new Refusal.NotFound();
        }

        if ((community.Lacks(CommunityRole.Owner) ?? community.Inactive) is { } refusal)
        {
            return refusal;
        }

        if (otherId == userId)
        {
            return null;
        }

        if (!mayUse || await CommunitySql.FindMemberAsync(connection, transaction, communityId, otherId,
            cancellationToken) is not { State: CommunityMemberState.Accepted })
        {
            return new Refusal.NotFound();
        }

        // First one down, then the other up: a community never has two owners.
        await SetRoleAsync(connection, transaction, communityId, userId, CommunityRole.Admin, now, cancellationToken);
        await SetRoleAsync(connection, transaction, communityId, otherId, CommunityRole.Owner, now, cancellationToken);
        await TellRoleAsync(connection, transaction, communityId, otherId, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    // The first row says that the account may use Discovery and what the caller may see, so an empty list and a refusal
    // differ.
    public async Task<Outcome<Page<CommunityMember>>> ListAsync(Guid userId, Guid communityId,
        CommunityMemberState state, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var command = dataSource.CreateCommand($"""
            SELECT allowed.sees, allowed.may_list, f.since, f.role, {GroupPersonSql.Columns("f.user_id")}
            FROM (SELECT coalesce(v.sees, false) AS sees,
                         coalesce(v.sees AND v.state = 2 AND (@state = 2 OR v.role >= 3), false) AS may_list
                  FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
                  LEFT JOIN LATERAL (
                      SELECT {CommunitySql.Visible} AS sees, me.state, me.role FROM wecan.communities c
                      LEFT JOIN wecan.community_members me ON me.community_id = c.id AND me.user_id = @user
                      WHERE c.id = @community) v ON true) allowed
            LEFT JOIN LATERAL (
                SELECT * FROM (
                    SELECT m.user_id, m.role, CASE m.state WHEN 2 THEN m.joined_at WHEN 6 THEN m.closed_at
                                                           ELSE m.created_at END AS since
                    FROM wecan.community_members m WHERE m.community_id = @community AND m.state = @state) l
                WHERE @at::timestamptz IS NULL OR (l.since, l.user_id) < (@at, @after)
                ORDER BY l.since DESC, l.user_id DESC
                LIMIT @limit
            ) f ON allowed.may_list
            {GroupPersonSql.Joins("f.user_id")}
            ORDER BY f.since DESC, f.user_id DESC
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("community", NpgsqlDbType.Uuid, communityId);
        command.Add("state", NpgsqlDbType.Smallint, (short)state);
        command.Add("at", NpgsqlDbType.TimestampTz, (object?)page.After?.At ?? DBNull.Value);
        command.Add("after", NpgsqlDbType.Uuid, (object?)page.After?.Id ?? DBNull.Value);
        command.Add("limit", NpgsqlDbType.Integer, page.Fetch);
        List<CommunityMember>? items = null;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!reader.GetBoolean(1))
            {
                return new Outcome<Page<CommunityMember>>.Refused(
                    reader.GetBoolean(0) ? new Refusal.RoleRequired() : new Refusal.NotFound());
            }

            items ??= [];
            if (!await reader.IsDBNullAsync(2, cancellationToken))
            {
                items.Add(new CommunityMember(GroupPersonSql.Read(reader, 4, storage),
                    (CommunityRole)reader.GetInt16(3), state,
                    await reader.GetFieldValueAsync<DateTimeOffset>(2, cancellationToken)));
            }
        }

        return items is null
            ? new Outcome<Page<CommunityMember>>.Refused(new Refusal.NotEligible())
            : new Outcome<Page<CommunityMember>>.Done(
                page.ToPage(items, item => new PageCursor(item.Since, item.Person.UserId)));
    }

    private static Outcome<CommunityMemberState>.Refused Refused(Refusal reason) => new(reason);

    // Becomes a member or starts to wait. An answered invitation is forgotten, and so is an earlier removal.
    private static async Task EnterAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid communityId,
        Guid userId, CommunityMemberState state, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.community_members AS m (community_id, user_id, state, created_at, joined_at, role_at)
            VALUES (@community, @user, @state, @now, @joined, @joined)
            ON CONFLICT (community_id, user_id) DO UPDATE
            SET state = @state, created_at = @now, joined_at = @joined, role_at = @joined, closed_at = NULL,
                invited_at = NULL, invited_by = NULL, needs_approval = m.needs_approval AND @joined::timestamptz IS NULL
            """, connection, transaction);
        command.Add("community", NpgsqlDbType.Uuid, communityId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("state", NpgsqlDbType.Smallint, (short)state);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        command.Add("joined", NpgsqlDbType.TimestampTz,
            state is CommunityMemberState.Accepted ? (object)now : DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Ends a request, an invitation or a membership, with the notifications about it.
    private static async Task ExitAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid communityId,
        Guid userId, CommunityMemberState from, CommunityMemberState to, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.community_members
            SET state = @state, role = 1, invited_by = NULL, closed_at = greatest(@now, created_at),
                needs_approval = needs_approval OR @removed
            WHERE community_id = @community AND user_id = @user
            """, connection, transaction))
        {
            command.Add("community", NpgsqlDbType.Uuid, communityId);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("state", NpgsqlDbType.Smallint, (short)to);
            command.Add("removed", NpgsqlDbType.Boolean,
                to is CommunityMemberState.Removed or CommunityMemberState.Banned);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await EndWaitingAsync(connection, transaction, communityId, userId, from, now, cancellationToken);
    }

    // A request that no longer waits is taken back from those who answer, and an answered invitation from the person.
    private static async Task EndWaitingAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid communityId, Guid userId, CommunityMemberState? from, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (from is CommunityMemberState.Pending)
        {
            await CommunitySql.SettleRequestsAsync(connection, transaction, communityId, now, cancellationToken);
        }
        else if (from is CommunityMemberState.Invited)
        {
            await Outbox.WithdrawAsync(connection, transaction, NotificationKind.CommunityInvited, userId, communityId,
                now, cancellationToken);
        }
    }

    private static async Task SetRoleAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid communityId, Guid userId, CommunityRole role, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            UPDATE wecan.community_members SET role = @role, role_at = greatest(@now, joined_at)
            WHERE community_id = @community AND user_id = @user
            """, connection, transaction);
        command.Add("community", NpgsqlDbType.Uuid, communityId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("role", NpgsqlDbType.Smallint, (short)role);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    // Only the last change of a role is worth a notification.
    private static async Task TellRoleAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid communityId, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await Outbox.WithdrawAsync(connection, transaction, NotificationKind.CommunityRoleChanged, userId, communityId,
            now, cancellationToken);
        await Outbox.AddAsync(connection, transaction, NotificationKind.CommunityRoleChanged, userId, actorId: null,
            communityId, now, cancellationToken);
    }

    private static async Task<bool> HasOthersAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid communityId, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (SELECT FROM wecan.community_members
                           WHERE community_id = @community AND state = 2 AND user_id <> @user)
            """, connection, transaction);
        command.Add("community", NpgsqlDbType.Uuid, communityId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<bool> AreConnectedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid otherId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT wecan.may_interact(@user, @other)
                   AND EXISTS (SELECT FROM wecan.connections WHERE status = 2 AND low_id = least(@user, @other)
                                 AND high_id = greatest(@user, @other))
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("other", NpgsqlDbType.Uuid, otherId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
