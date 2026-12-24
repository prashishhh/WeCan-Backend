using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Now.Sessions;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Now;
using WeCan.Domain.Features.Profiles;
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
    /// Whether the session <c>s</c> is meant for the person <c>@user</c> (decision C14) and its publisher can be found by
    /// them. The list and an invitation ask the same question, so nobody can invite where they could not look.
    /// </summary>
    public const string MeantForUser = """
        ((s.audience = 1
          AND s.area_code = (SELECT p.area_code FROM wecan.discovery_profiles p WHERE p.user_id = @user)
          AND s.intents && ARRAY(SELECT i.intent FROM wecan.user_intents i WHERE i.user_id = @user))
         OR (s.audience = 2
             AND EXISTS (SELECT FROM wecan.connections k
                         WHERE k.low_id = least(@user, s.user_id) AND k.high_id = greatest(@user, s.user_id)
                           AND k.status = 2)))
        AND wecan.can_discover(@user, s.user_id)
        """;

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

    /// <summary>Lets the actions of one person that count towards a limit or a rule take turns.</summary>
    public static async Task TakeTurnAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string purpose,
        Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@purpose || ':' || @user::text, 0))", connection,
            transaction);
        command.Add("purpose", NpgsqlDbType.Text, purpose);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>
    /// Whether the person appears to others. Their profile cannot be hidden until the transaction ends.
    /// </summary>
    public static async Task<bool> LockVisibilityAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.lock_visibility(@user)", connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    /// <summary>
    /// Keeps the account of somebody who will be told something from changing. It comes before the lock on a session.
    /// </summary>
    public static async Task HoldAccountAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.hold_account(@user)", connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
