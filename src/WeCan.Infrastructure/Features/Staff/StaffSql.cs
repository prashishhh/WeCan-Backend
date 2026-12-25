using Npgsql;
using NpgsqlTypes;
using WeCan.Domain.Features.Staff;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Staff;

/// <summary>Statements shared by the staff stores.</summary>
internal static class StaffSql
{
    /// <summary>Adds to the record of staff actions, in the transaction of the action itself.</summary>
    /// <param name="connection">The connection of the action.</param>
    /// <param name="transaction">The transaction of the action.</param>
    /// <param name="kind">What was done.</param>
    /// <param name="staffId">Who did it. Null only for the server command.</param>
    /// <param name="subjectStaffId">The staff account it was done to, when it is another one's.</param>
    /// <param name="reason">Why.</param>
    /// <param name="at">When.</param>
    /// <param name="cancellationToken">Cancels the action.</param>
    public static async Task RecordAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        StaffActionKind kind, Guid? staffId, Guid? subjectStaffId, string? reason, DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.staff_actions (id, staff_id, kind, subject_staff_id, reason, created_at)
            VALUES (@id, @staff, @kind, @subject, @reason, @now)
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("staff", NpgsqlDbType.Uuid, (object?)staffId ?? DBNull.Value);
        command.Add("kind", NpgsqlDbType.Smallint, (short)kind);
        command.Add("subject", NpgsqlDbType.Uuid, (object?)subjectStaffId ?? DBNull.Value);
        command.Add("reason", NpgsqlDbType.Text, (object?)reason ?? DBNull.Value);
        command.Add("now", NpgsqlDbType.TimestampTz, at);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
