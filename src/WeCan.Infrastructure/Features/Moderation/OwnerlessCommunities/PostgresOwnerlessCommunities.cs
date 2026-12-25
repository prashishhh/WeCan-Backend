using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.OwnerlessCommunities;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Domain.Features.Communities;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.OwnerlessCommunities;

/// <summary>Communities without an owner, on the moderation role. It reads them and changes one only by a function.</summary>
internal sealed class PostgresOwnerlessCommunities(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource) : IOwnerlessCommunities
{
    public async Task<OwnerlessCommunity?> FindAsync(Guid staffId, Guid communityId,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        OwnerlessCommunity community;
        await using (var command = new NpgsqlCommand("""
            SELECT c.name, c.description, c.rules, u.id, u.username, n.display_name, u.status, c.read_only_at,
                   (SELECT count(*)::int FROM wecan.community_members m
                    WHERE m.community_id = c.id AND m.state = 2)
            FROM wecan.communities c
            JOIN wecan.users u ON u.id = c.former_owner_id
            LEFT JOIN wecan.user_profiles n ON n.user_id = u.id
            WHERE c.id = @community AND c.state = 4 AND wecan.staff_may_handle(@staff, u.id)
            """, connection))
        {
            command.Add("community", NpgsqlDbType.Uuid, communityId);
            command.Add("staff", NpgsqlDbType.Uuid, staffId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            community = new OwnerlessCommunity(communityId, reader.GetString(0), reader.GetString(1),
                reader.GetString(2), await ReadPersonAsync(reader, 3, cancellationToken),
                await reader.GetFieldValueAsync<DateTimeOffset>(7, cancellationToken), reader.GetInt32(8), []);
        }

        return community with
        {
            Candidates = await ReadCandidatesAsync(connection, staffId, communityId, cancellationToken)
        };
    }

    public async Task<DecisionOutcome> NameOwnerAsync(Guid communityId, Guid userId, StaffDecision decision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var command = new NpgsqlCommand("SELECT wecan.name_community_owner(@community, @user, @now)",
            connection, transaction))
        {
            command.Add("community", NpgsqlDbType.Uuid, communityId);
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
            if (!(bool)(await command.ExecuteScalarAsync(cancellationToken))!)
            {
                return new DecisionOutcome.NotFound();
            }
        }

        // Nothing is saved yet. A member of the team gives no community to themselves or to somebody close.
        if (!await ModerationSql.MayHandleAsync(connection, transaction, decision.StaffId, userId, cancellationToken))
        {
            return new DecisionOutcome.ConflictOfInterest();
        }

        await ModerationSql.TellAsync(connection, transaction, NotificationKind.CommunityRoleChanged, userId,
            communityId, decision.At, cancellationToken);
        await ModerationSql.RecordAsync(connection, transaction, StaffActionKind.CommunityOwnerNamed, decision,
            new ModerationSql.Details(userId, Record: ReportTarget.Community, RecordId: communityId),
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    private static async Task<IReadOnlyList<OwnerCandidate>> ReadCandidatesAsync(NpgsqlConnection connection,
        Guid staffId, Guid communityId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT u.id, u.username, n.display_name, u.status, m.role, m.joined_at
            FROM wecan.community_members m
            JOIN wecan.users u ON u.id = m.user_id AND u.status = 1
            LEFT JOIN wecan.user_profiles n ON n.user_id = u.id
            WHERE m.community_id = @community AND m.state = 2 AND wecan.staff_may_handle(@staff, u.id)
            ORDER BY m.role DESC, m.joined_at, m.user_id
            LIMIT @most
            """, connection);
        command.Add("community", NpgsqlDbType.Uuid, communityId);
        command.Add("staff", NpgsqlDbType.Uuid, staffId);
        command.Add("most", NpgsqlDbType.Integer, ModerationRules.CandidatesShown);
        var candidates = new List<OwnerCandidate>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            candidates.Add(new OwnerCandidate(await ReadPersonAsync(reader, 0, cancellationToken),
                (CommunityRole)reader.GetInt16(4),
                await reader.GetFieldValueAsync<DateTimeOffset>(5, cancellationToken)));
        }

        return candidates;
    }

    private static async Task<ReviewedPerson> ReadPersonAsync(NpgsqlDataReader reader, int start,
        CancellationToken cancellationToken) => new(reader.GetGuid(start),
        await reader.TextAsync(start + 1, cancellationToken), await reader.TextAsync(start + 2, cancellationToken),
        (AccountStatus)reader.GetInt16(start + 3));
}
