using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.Notices;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Safety;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.Notices;

/// <summary>Notices from staff, read by the person they are for, on the notifications role.</summary>
internal sealed class PostgresAccountNotices(
    [FromKeyedServices(DependencyInjection.NotificationsDatabase)] NpgsqlDataSource dataSource) : IAccountNotices
{
    public async Task<AccountNoticeReading> FindAsync(Guid userId, Guid noticeId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT wecan.can_use_discovery(@user), n.kind, n.rule, n.target_type, n.created_at
            FROM (VALUES (1)) one(row)
            LEFT JOIN wecan.account_notices n ON n.id = @notice AND n.user_id = @user
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("notice", NpgsqlDbType.Uuid, noticeId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        if (!reader.GetBoolean(0))
        {
            return new AccountNoticeReading.NotEligible();
        }

        return await reader.IsDBNullAsync(1, cancellationToken)
            ? new AccountNoticeReading.NotFound()
            : new AccountNoticeReading.Found(new AccountNotice(noticeId, (AccountNoticeKind)reader.GetInt16(1),
                (ReportReason)reader.GetInt16(2),
                await reader.IsDBNullAsync(3, cancellationToken) ? null : (ReportTarget)reader.GetInt16(3),
                await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken)));
    }
}
