using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Bands.Bands;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Bands;
using WeCan.Domain.Features.Registration;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Bands;

/// <summary>Bands on their own role, which reaches nothing else about a person.</summary>
/// <remarks>
/// <para>
/// Every change first holds the account row and then takes the turn of the person, so the changes of one person never
/// overlap: a band cannot be connected while a permission is being withdrawn. The completion of an account deletion
/// locks the account row before it removes the band, which is the same order.
/// </para>
/// <para>
/// A connected band always has both permissions. Withdrawing one removes the connection in the same transaction, and
/// every decision is written to the consent history with it.
/// </para>
/// </remarks>
internal sealed class PostgresBands([FromKeyedServices(DependencyInjection.BandDatabase)] NpgsqlDataSource dataSource)
    : IBands
{
    public async Task<BandState?> ReadAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT b.connection_id, b.model, b.firmware_version, b.connected_at, b.last_saved_at
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.band_connections b ON b.user_id = @user
            """, connection);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        ConnectedBand? band = null;
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            if (!await reader.ReadAsync(cancellationToken))
            {
                return null;
            }

            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                band = new ConnectedBand(reader.GetGuid(0), reader.GetString(1),
                    await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetString(2),
                    await reader.GetFieldValueAsync<DateTimeOffset>(3, cancellationToken),
                    await reader.IsDBNullAsync(4, cancellationToken)
                        ? null : await reader.GetFieldValueAsync<DateTimeOffset>(4, cancellationToken));
            }
        }

        return new BandState(await PermissionsAsync(connection, transaction: null, userId, cancellationToken), band);
    }

    public async Task<Refusal?> GiveAsync(Guid userId, BandConsent permission, Guid documentId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await TakeTurnAsync(connection, transaction, userId, cancellationToken);
        var current = (await PermissionsAsync(connection, transaction, userId, cancellationToken))
            .Single(item => item.Permission == permission);
        if (current.Document is not { } document)
        {
            return new Refusal.Unavailable("consent_unavailable");
        }

        if (document.Id != documentId)
        {
            return new Refusal.Conflict("consent_outdated");
        }

        if (current is { GivenAt: not null, NeedsRenewal: false })
        {
            return null;
        }

        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.band_permissions (user_id, kind, consent_document_id, given_at)
            VALUES (@user, @kind, @document, @now)
            ON CONFLICT (user_id, kind) DO UPDATE
            SET consent_document_id = EXCLUDED.consent_document_id, given_at = EXCLUDED.given_at
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("kind", NpgsqlDbType.Smallint, (short)permission);
            command.Add("document", NpgsqlDbType.Uuid, document.Id);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await RecordConsentAsync(connection, transaction, userId, document.Id, ConsentAction.Accept, now,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task WithdrawAsync(Guid userId, BandConsent permission, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await DiscoveryAccountSql.HoldAccountAsync(connection, transaction, userId, cancellationToken);
        await TakeTurnAsync(connection, transaction, userId, cancellationToken);
        await WithdrawAsync(connection, transaction, userId, [permission], now, cancellationToken);
        await DisconnectAsync(connection, transaction, userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<Refusal?> ConnectAsync(Guid userId, ConnectingBand band, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(band);
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new Refusal.NotEligible();
        }

        await TakeTurnAsync(connection, transaction, userId, cancellationToken);
        await using (var connected = new NpgsqlCommand(
            "SELECT connection_id FROM wecan.band_connections WHERE user_id = @user", connection, transaction))
        {
            connected.Add("user", NpgsqlDbType.Uuid, userId);
            if (await connected.ExecuteScalarAsync(cancellationToken) is Guid existing && existing != band.ConnectionId)
            {
                return new Refusal.Conflict("band_already_connected");
            }
        }

        // A newer document is a reason to ask again before a band starts, also when an older one was accepted.
        if ((await PermissionsAsync(connection, transaction, userId, cancellationToken))
            .Any(item => item.GivenAt is null || item.NeedsRenewal))
        {
            return new Refusal.Conflict("permission_required");
        }

        // The same pairing again keeps its time and takes over a firmware update.
        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.band_connections (user_id, connection_id, model, firmware_version, connected_at)
            VALUES (@user, @connection, @model, @firmware, @now)
            ON CONFLICT (user_id) DO UPDATE
            SET model = EXCLUDED.model, firmware_version = EXCLUDED.firmware_version
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("connection", NpgsqlDbType.Uuid, band.ConnectionId);
            command.Add("model", NpgsqlDbType.Text, band.Model);
            command.Add("firmware", NpgsqlDbType.Text, (object?)band.FirmwareVersion ?? DBNull.Value);
            command.Add("now", NpgsqlDbType.TimestampTz, now);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    public async Task DisconnectAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await DiscoveryAccountSql.HoldAccountAsync(connection, transaction, userId, cancellationToken);
        await TakeTurnAsync(connection, transaction, userId, cancellationToken);
        await DisconnectAsync(connection, transaction, userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task DeleteAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        now = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await DiscoveryAccountSql.HoldAccountAsync(connection, transaction, userId, cancellationToken);
        await TakeTurnAsync(connection, transaction, userId, cancellationToken);
        await WithdrawAsync(connection, transaction, userId, BandConsentCodes.All, now, cancellationToken);
        await using (var command = new NpgsqlCommand("SELECT wecan.delete_band_data(@user)", connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Lets everything that changes the band of one person take turns.</summary>
    internal static Task TakeTurnAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        CancellationToken cancellationToken) =>
        DiscoveryAccountSql.TakeTurnAsync(connection, transaction, "band", userId, cancellationToken);

    /// <summary>Every permission with the newest document in force. The database clock decides, as at registration.</summary>
    private static async Task<IReadOnlyList<BandPermissionState>> PermissionsAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT k.kind, p.given_at, coalesce(p.consent_document_id <> d.id, false), d.id, d.version, d.document_url
            FROM unnest(@kinds, @types) AS k (kind, document_type)
            LEFT JOIN wecan.band_permissions p ON p.user_id = @user AND p.kind = k.kind
            LEFT JOIN LATERAL (
                SELECT c.id, c.version, c.document_url FROM wecan.consent_documents c
                WHERE c.document_type = k.document_type AND c.published_at <= statement_timestamp()
                ORDER BY c.published_at DESC, c.id DESC LIMIT 1) d ON true
            ORDER BY k.kind
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("kinds", NpgsqlDbType.Array | NpgsqlDbType.Smallint,
            BandConsentCodes.All.Select(permission => (short)permission).ToArray());
        command.Add("types", NpgsqlDbType.Array | NpgsqlDbType.Text,
            BandConsentCodes.All.Select(BandConsentCodes.Code).ToArray());
        var permissions = new List<BandPermissionState>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            permissions.Add(new BandPermissionState(
                (BandConsent)reader.GetInt16(0),
                await reader.IsDBNullAsync(1, cancellationToken)
                    ? null
                    : await reader.GetFieldValueAsync<DateTimeOffset>(1, cancellationToken),
                reader.GetBoolean(2),
                await reader.IsDBNullAsync(3, cancellationToken)
                    ? null
                    : new BandDocument(reader.GetGuid(3), reader.GetString(4), DocumentUrl(reader.GetString(5)))));
        }

        return permissions;
    }

    private static async Task WithdrawAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        IEnumerable<BandConsent> permissions, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var accepted = new List<Guid>();
        await using (var command = new NpgsqlCommand("""
            DELETE FROM wecan.band_permissions WHERE user_id = @user AND kind = ANY(@kinds)
            RETURNING consent_document_id
            """, connection, transaction))
        {
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("kinds", NpgsqlDbType.Array | NpgsqlDbType.Smallint,
                permissions.Select(permission => (short)permission).ToArray());
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                accepted.Add(reader.GetGuid(0));
            }
        }

        foreach (var document in accepted)
        {
            await RecordConsentAsync(connection, transaction, userId, document, ConsentAction.Withdraw, now,
                cancellationToken);
        }
    }

    private static async Task DisconnectAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("DELETE FROM wecan.band_connections WHERE user_id = @user",
            connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task RecordConsentAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, Guid documentId, ConsentAction action, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO wecan.user_consents (id, user_id, consent_document_id, action, recorded_at)
            VALUES (@id, @user, @document, @action, @now)
            """, connection, transaction);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("document", NpgsqlDbType.Uuid, documentId);
        command.Add("action", NpgsqlDbType.Smallint, (short)action);
        command.Add("now", NpgsqlDbType.TimestampTz, now);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static Uri DocumentUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps
            && string.IsNullOrEmpty(url.UserInfo)
                ? url
                : throw new InvalidOperationException("Invalid published band document URL.");
}
