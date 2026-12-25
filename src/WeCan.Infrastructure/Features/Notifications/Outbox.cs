using Npgsql;
using NpgsqlTypes;
using WeCan.Domain.Features.Notifications;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Notifications;

/// <summary>Leaves events for the notification service, inside the transaction of the action they report.</summary>
/// <remarks>Each feature writes on its own database role, which may add an event and never read one.</remarks>
internal static class Outbox
{
    /// <summary>Tells a person that something happened.</summary>
    /// <param name="connection">The connection of the action.</param>
    /// <param name="transaction">The transaction of the action.</param>
    /// <param name="kind">What happened.</param>
    /// <param name="recipientId">Who is told.</param>
    /// <param name="actorId">Who did it, or null when nobody did.</param>
    /// <param name="subjectId">The record it is about.</param>
    /// <param name="now">When it happened.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public static Task AddAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, NotificationKind kind,
        Guid recipientId, Guid? actorId, Guid subjectId, DateTimeOffset now, CancellationToken cancellationToken) =>
        WriteAsync(connection, transaction, kind, recipientId, actorId, subjectId, isWithdrawal: false, now,
            cancellationToken);

    /// <summary>Takes back an earlier notification of the same kind, recipient and subject, because it is over.</summary>
    public static Task WithdrawAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, NotificationKind kind,
        Guid recipientId, Guid subjectId, DateTimeOffset now, CancellationToken cancellationToken) =>
        WriteAsync(connection, transaction, kind, recipientId, actorId: null, subjectId, isWithdrawal: true, now,
            cancellationToken);

    private static async Task WriteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        NotificationKind kind, Guid recipientId, Guid? actorId, Guid subjectId, bool isWithdrawal, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.outbox_events (kind, recipient_id, actor_id, subject_id, is_withdrawal, created_at)
            VALUES (@kind, @recipient, @actor, @subject, @withdrawal, @now)
            """, connection, transaction);
        command.Add("kind", NpgsqlDbType.Smallint, (short)kind);
        command.Add("recipient", NpgsqlDbType.Uuid, recipientId);
        command.Add("actor", NpgsqlDbType.Uuid, (object?)actorId ?? DBNull.Value);
        command.Add("subject", NpgsqlDbType.Uuid, subjectId);
        command.Add("withdrawal", NpgsqlDbType.Boolean, isWithdrawal);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
