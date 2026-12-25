using Npgsql;
using NpgsqlTypes;
using WeCan.Domain.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Profiles;

/// <summary>Asks which parts of the setup a person still has to do before a feature opens for them (C5).</summary>
internal static class ProfileSetupSql
{
    /// <summary>The missing fields, in the order the app asks for them.</summary>
    /// <param name="connection">The connection of the feature's role.</param>
    /// <param name="transaction">The transaction of the action, or null for a read.</param>
    /// <param name="userId">The account.</param>
    /// <param name="needsPhoto">
    /// Whether an approved photo is needed too. Looking around needs none, because the photo may still wait for staff.
    /// </param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static async Task<IReadOnlyList<ProfileField>> MissingAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, Guid userId, bool needsPhoto, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT has_intents, has_interests, has_area, has_bio, has_photo FROM wecan.profile_setup(@user)
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return DiscoveryProfileRules.Missing(reader.GetBoolean(0), reader.GetBoolean(1), reader.GetBoolean(2),
            reader.GetBoolean(3), !needsPhoto || reader.GetBoolean(4));
    }
}
