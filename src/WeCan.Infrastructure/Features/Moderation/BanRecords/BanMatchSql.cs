using Npgsql;
using NpgsqlTypes;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Registration;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.BanRecords;

/// <summary>The questions a sign-up asks about bans, on the account-creation role, which cannot read any.</summary>
internal static class BanMatchSql
{
    /// <summary>A ban that the contact of a sign-up belongs to.</summary>
    internal sealed record Match(Guid BanId, bool StopsSignUp, SignUpReviewState Review);

    /// <summary>Returns null when nothing matches, or when nothing is kept at all.</summary>
    public static async Task<Match?> FindAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        BanCodes codes, RegistrationMethod method, string? destination, string? providerKey, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (!codes.IsOn)
        {
            return null;
        }

        await using var command = new NpgsqlCommand(
            "SELECT ban, matched, review FROM wecan.ban_match(@kinds, @codes, @now, @refused)", connection, transaction);
        AddCodes(command, codes.OfSignUp(method, destination, providerKey), now);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new Match(reader.GetGuid(0), BanRecordRules.StopsSignUp(
                    (await reader.GetFieldValueAsync<short[]>(1, cancellationToken)).Cast<BanIdentifierKind>()),
                (SignUpReviewState)reader.GetInt16(2))
            : null;
    }

    /// <summary>Leaves a note for staff that a new account has the phone number of a banned person.</summary>
    public static async Task NoteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid banId,
        Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.note_banned_number(@id, @ban, @user, @now)",
            connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("ban", NpgsqlDbType.Uuid, banId);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Adds the parameters that <c>ban_match</c> and <c>ask_sign_up_review</c> share.</summary>
    public static void AddCodes(NpgsqlCommand command, (short[] Kinds, byte[][] Codes) contacts, DateTimeOffset now)
    {
        command.Add("kinds", NpgsqlDbType.Array | NpgsqlDbType.Smallint, contacts.Kinds);
        command.Add("codes", NpgsqlDbType.Array | NpgsqlDbType.Bytea, contacts.Codes);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("refused", NpgsqlDbType.TimestampTz,
            RegistrationSql.Truncate(now - BanRecordRules.AskAgainAfter));
    }
}
