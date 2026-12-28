using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Now;
using WeCan.Domain.Features.Profiles;
using WeCan.Infrastructure.Features.Notifications;
using WeCan.Infrastructure.Features.Profiles.ChoiceLists;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Now;

/// <summary>The parts of the queries that sessions and invitations share.</summary>
internal static class NowSql
{
    /// <summary>
    /// The columns <see cref="Details"/> expects, in order, from a session <c>s</c>, its category <c>c</c> and its area
    /// <c>a</c>.
    /// </summary>
    public const string DetailColumns =
        $"s.intents, s.category_code, c.name_en, c.name_ne, s.note, s.audience, s.starts_at, s.ends_at, {AreaRow.Columns}";

    /// <summary>
    /// Whether the person <c>@user</c> belongs to the audience of the session <c>s</c> (decision C14).
    /// </summary>
    public const string InAudience = """
        ((s.audience = 1
          AND s.area_code = (SELECT p.area_code FROM wecan.discovery_profiles p WHERE p.user_id = @user)
          AND s.intents && ARRAY(SELECT i.intent FROM wecan.user_intents i WHERE i.user_id = @user))
         OR (s.audience = 2
             AND EXISTS (SELECT FROM wecan.connections k
                         WHERE k.low_id = least(@user, s.user_id) AND k.high_id = greatest(@user, s.user_id)
                           AND k.status = 2)))
        """;

    /// <summary>
    /// Whether the session <c>s</c> is meant for the person <c>@user</c> and its publisher can be found by them. The list
    /// and an invitation ask the same question, so nobody can invite where they could not look.
    /// </summary>
    public const string MeantForUser = $"{InAudience} AND wecan.can_discover(@user, s.user_id)";

    /// <summary>Reads what a session says, from columns that start at the given position.</summary>
    public static NowDetails Details(NpgsqlDataReader reader, int start) => new(
        [.. reader.GetFieldValue<short[]>(start).Select(intent => (Intent)intent)],
        reader.IsDBNull(start + 1)
            ? null
            : new Choice(reader.GetString(start + 1), reader.GetString(start + 2), reader.GetString(start + 3)),
        reader.IsDBNull(start + 4) ? null : reader.GetString(start + 4),
        AreaRow.Read(reader, start + 8),
        (NowAudience)reader.GetInt16(start + 5),
        reader.GetFieldValue<DateTimeOffset>(start + 6),
        reader.GetFieldValue<DateTimeOffset>(start + 7));

    /// <summary>Moves an open session to another open state.</summary>
    public static async Task SetStatusAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid sessionId,
        NowStatus status, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("UPDATE wecan.now_sessions SET status = @status WHERE id = @id",
            connection, transaction);
        command.Add("status", NpgsqlDbType.Smallint, (short)status);
        command.Add("id", NpgsqlDbType.Uuid, sessionId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Tells one of two people that the other ended their accepted plan, and takes back the good news the sender got.
    /// </summary>
    /// <param name="connection">The connection of the action.</param>
    /// <param name="transaction">The transaction of the action.</param>
    /// <param name="invitationId">The invitation that was accepted.</param>
    /// <param name="inviterId">Its sender.</param>
    /// <param name="userId">Who ended the plan.</param>
    /// <param name="otherId">Who is told.</param>
    /// <param name="now">When it happened.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public static async Task TellCancelledAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid invitationId, Guid inviterId, Guid userId, Guid otherId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await Outbox.WithdrawAsync(connection, transaction, NotificationKind.NowInvitationAccepted, inviterId,
            invitationId, now, cancellationToken);
        await Outbox.AddAsync(connection, transaction, NotificationKind.NowPlanCancelled, otherId, userId, invitationId,
            now, cancellationToken);
    }

    /// <summary>
    /// Closes a session with everything that belongs to it. Returns false when it was closed already.
    /// </summary>
    public static async Task<bool> CloseAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid sessionId, NowStatus status, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.close_now_session(@id, @status, @now)", connection,
            transaction);
        command.Add("id", NpgsqlDbType.Uuid, sessionId);
        command.Add("status", NpgsqlDbType.Smallint, (short)status);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
