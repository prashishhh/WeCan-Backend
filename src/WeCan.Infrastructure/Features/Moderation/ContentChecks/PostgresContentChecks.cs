using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.ContentChecks;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Moderation.ReportCases;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Safety;
using WeCan.Domain.Features.Staff;
using WeCan.Domain.Features.Users;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.ContentChecks;

/// <summary>The check of content on the moderation role.</summary>
/// <remarks>
/// The role reads only the copy. <c>wecan.decide_check</c> locks the record as its owner's own changes do and changes it,
/// so content is decided once and never after its owner took it back.
/// </remarks>
internal sealed class PostgresContentChecks(
    [FromKeyedServices(DependencyInjection.ModerationDatabase)] NpgsqlDataSource dataSource) : IContentChecks
{
    private static readonly JsonSerializerOptions CopyFormat = new(JsonSerializerDefaults.Web);

    public async Task<ContentCheck?> FindAsync(Guid staffId, Guid checkId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT k.target_type, k.target_id, u.id, u.username, n.display_name, u.status, k.content, k.sent_at,
                   (SELECT count(*)::int FROM wecan.content_checks b
                    WHERE b.target_type = k.target_type AND b.target_id = k.target_id AND NOT b.is_approved),
                   k.current
            FROM wecan.content_checks k
            JOIN wecan.users u ON u.id = k.owner_id AND u.status = 1
            LEFT JOIN wecan.user_profiles n ON n.user_id = u.id
            WHERE k.id = @check AND k.decided_at IS NULL AND wecan.staff_may_handle(@staff, k.owner_id)
            """);
        command.Add("check", NpgsqlDbType.Uuid, checkId);
        command.Add("staff", NpgsqlDbType.Uuid, staffId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new ContentCheck(checkId, (ReportTarget)reader.GetInt16(0), reader.GetGuid(1),
                new ReviewedPerson(reader.GetGuid(2), await reader.TextAsync(3, cancellationToken),
                    await reader.TextAsync(4, cancellationToken), (AccountStatus)reader.GetInt16(5)),
                JsonSerializer.Deserialize<CheckedContent>(reader.GetString(6), CopyFormat)!,
                await reader.GetFieldValueAsync<DateTimeOffset>(7, cancellationToken), reader.GetInt32(8),
                await reader.IsDBNullAsync(9, cancellationToken)
                    ? null : JsonSerializer.Deserialize<CheckedContent>(reader.GetString(9), CopyFormat))
            : null;
    }

    public async Task<DecisionOutcome> DecideAsync(Guid checkId, bool approve, StaffDecision decision,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (await ReadAsync(connection, transaction, checkId, cancellationToken) is not var (target, targetId, ownerId, isChange)
            || !await ModerationSql.MayHandleAsync(connection, transaction, decision.StaffId, ownerId,
                cancellationToken))
        {
            return new DecisionOutcome.NotFound();
        }

        await using (var command = new NpgsqlCommand(
            "SELECT wecan.decide_check(@check, @approve, @message, @staff, @now)", connection, transaction))
        {
            command.Add("check", NpgsqlDbType.Uuid, checkId);
            command.Add("approve", NpgsqlDbType.Boolean, approve);
            command.Add("message", NpgsqlDbType.Text, (object?)decision.Reason?.Value ?? DBNull.Value);
            command.Add("staff", NpgsqlDbType.Uuid, decision.StaffId);
            command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decision.At));
            if (!(bool)(await command.ExecuteScalarAsync(cancellationToken))!)
            {
                return new DecisionOutcome.NotFound();
            }
        }

        await ModerationSql.TellAsync(connection, transaction, Notice(target, approve, isChange), ownerId, targetId, decision.At,
            cancellationToken);
        await ModerationSql.RecordAsync(connection, transaction,
            approve ? StaffActionKind.ContentApproved : StaffActionKind.ContentRefused, decision,
            new ModerationSql.Details(ownerId, Record: target, RecordId: targetId), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DecisionOutcome.Done();
    }

    public async Task<int> RemoveDecidedAsync(DateTimeOffset decidedBefore, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "DELETE FROM wecan.content_checks WHERE decided_at < @before");
        command.Add("before", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(decidedBefore));
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static NotificationKind Notice(ReportTarget target, bool approve, bool isChange) => target switch
    {
        ReportTarget.Community when isChange => approve
            ? NotificationKind.CommunityChangeApproved : NotificationKind.CommunityChangeRefused,
        ReportTarget.Event when isChange => approve
            ? NotificationKind.EventChangeApproved : NotificationKind.EventChangeRefused,
        ReportTarget.Opportunity when isChange => approve
            ? NotificationKind.OpportunityChangeApproved : NotificationKind.OpportunityChangeRefused,
        ReportTarget.Community when approve => NotificationKind.CommunityApproved,
        ReportTarget.Community => NotificationKind.CommunityRefused,
        ReportTarget.Event when approve => NotificationKind.EventApproved,
        ReportTarget.Event => NotificationKind.EventRefused,
        ReportTarget.Opportunity when approve => NotificationKind.OpportunityApproved,
        ReportTarget.Opportunity => NotificationKind.OpportunityRefused,
        _ => throw new InvalidOperationException("Unexpected checked content.")
    };

    private static async Task<(ReportTarget Target, Guid TargetId, Guid OwnerId, bool IsChange)?> ReadAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Guid checkId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT target_type, target_id, owner_id, change IS NOT NULL FROM wecan.content_checks WHERE id = @check", connection,
            transaction);
        command.Add("check", NpgsqlDbType.Uuid, checkId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? ((ReportTarget)reader.GetInt16(0), reader.GetGuid(1), reader.GetGuid(2), reader.GetBoolean(3))
            : null;
    }
}
