using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Media.ProfilePhotos;
using WeCan.Domain.Features.Media;
using WeCan.Infrastructure.Features.Profiles;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Media.ProfilePhotos;

/// <summary>A person's photos on their own role, which can neither approve one nor reach an account.</summary>
/// <remarks>
/// Every change share-locks the account and then takes the lock on the person's photos, which the check by staff takes
/// too. The unique place of each photo is checked at the end of the transaction, so places can be swapped, and with the
/// range of places the database itself holds the limit of four.
/// </remarks>
internal sealed class PostgresProfilePhotos(
    [FromKeyedServices(DependencyInjection.PhotoDatabase)] NpgsqlDataSource dataSource) : IProfilePhotos
{
    private const int DeletedPerRun = 500;

    private sealed record Placed(Guid Id, PhotoState State, bool ShowsFace, short Position);

    public async Task<IReadOnlyList<ProfilePhoto>?> ListAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT m.id, m.storage_key, m.state, m.shows_face, m.refusal, m.replaces_id,
                   m.id = wecan.main_photo(@user)
            FROM (SELECT WHERE wecan.can_use_discovery(@user)) eligible
            LEFT JOIN wecan.media_files m ON m.owner_id = @user AND m.purpose = 1 AND m.state <> 4
            ORDER BY m.position NULLS LAST, m.state, m.uploaded_at, m.id
            """);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        List<ProfilePhoto>? photos = null;
        while (await reader.ReadAsync(cancellationToken))
        {
            photos ??= [];
            if (!await reader.IsDBNullAsync(0, cancellationToken))
            {
                photos.Add(new ProfilePhoto(reader.GetGuid(0), reader.GetString(1), (PhotoState)reader.GetInt16(2),
                    reader.GetBoolean(3),
                    await reader.IsDBNullAsync(4, cancellationToken) ? null : (PhotoRefusal)reader.GetInt16(4),
                    await reader.IsDBNullAsync(5, cancellationToken) ? null : reader.GetGuid(5),
                    !await reader.IsDBNullAsync(6, cancellationToken) && reader.GetBoolean(6)));
            }
        }

        return photos;
    }

    public async Task<PhotoChange> CanAddAsync(Guid userId, Guid? replaces, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        return await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken)
            ? Fits(await PlacedAsync(connection, transaction, userId, cancellationToken), replaces)
            : new PhotoChange.NotEligible();
    }

    public async Task ReserveAsync(string storageKey, DateTimeOffset until, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand(
            "INSERT INTO wecan.media_removals (storage_key, due_at) VALUES (@key, @until)");
        command.Add("key", NpgsqlDbType.Text, storageKey);
        command.Add("until", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(until));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<PhotoChange> AddAsync(Guid userId, string storageKey, Guid? replaces, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var at = RegistrationSql.Truncate(now);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new PhotoChange.NotEligible();
        }

        var placed = await PlacedAsync(connection, transaction, userId, cancellationToken);
        if (Fits(placed, replaces) is not PhotoChange.Done and var refused)
        {
            return refused;
        }

        // An approved photo stays until the new one is approved, and only the newest replacement waits. One that nobody
        // has seen yet is replaced at once.
        var old = placed.Find(photo => photo.Id == replaces);
        var waitsFor = old is { State: PhotoState.Approved } ? old.Id : (Guid?)null;
        if (waitsFor is not null)
        {
            await using var earlier = new NpgsqlCommand("""
                SELECT wecan.remove_photo(id, @now) FROM wecan.media_files WHERE replaces_id = @old AND state = 1
                """, connection, transaction);
            earlier.Add("old", NpgsqlDbType.Uuid, waitsFor);
            earlier.Add("now", NpgsqlDbType.TimestampTz, at);
            await earlier.ExecuteNonQueryAsync(cancellationToken);
        }
        else if (old is not null)
        {
            await RemoveAsync(connection, transaction, old.Id, at, cancellationToken);
        }

        await using (var command = new NpgsqlCommand("""
            INSERT INTO wecan.media_files (id, owner_id, purpose, storage_key, state, position, replaces_id, uploaded_at)
            VALUES (@id, @user, 1, @key, 1, @position, @replaces, @now);
            """, connection, transaction))
        {
            command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
            command.Add("user", NpgsqlDbType.Uuid, userId);
            command.Add("key", NpgsqlDbType.Text, storageKey);
            command.Add("position", NpgsqlDbType.Smallint,
                waitsFor is null ? old?.Position ?? FirstFree(placed) : DBNull.Value);
            command.Add("replaces", NpgsqlDbType.Uuid, (object?)waitsFor ?? DBNull.Value);
            command.Add("now", NpgsqlDbType.TimestampTz, at);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (!await TakeOutAsync(connection, transaction, storageKey, cancellationToken))
        {
            throw new InvalidOperationException("The stored files were already given up.");
        }

        await transaction.CommitAsync(cancellationToken);
        return new PhotoChange.Done();
    }

    public async Task<PhotoChange> OrderAsync(Guid userId, IReadOnlyList<Guid> photoIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(photoIds);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new PhotoChange.NotEligible();
        }

        var placed = await PlacedAsync(connection, transaction, userId, cancellationToken);
        if (placed.Count != photoIds.Count || !placed.TrueForAll(photo => photoIds.Contains(photo.Id)))
        {
            return new PhotoChange.UnknownPhoto();
        }

        var approved = photoIds.Select(id => placed.Find(photo => photo.Id == id)!)
            .Where(photo => photo.State == PhotoState.Approved).ToList();
        if (approved.Exists(photo => photo.ShowsFace) && !approved[0].ShowsFace)
        {
            return new PhotoChange.FaceFirst();
        }

        await using (var command = new NpgsqlCommand("""
            UPDATE wecan.media_files m SET position = o.place
            FROM unnest(@photos) WITH ORDINALITY o(id, place) WHERE m.id = o.id
            """, connection, transaction))
        {
            command.Add("photos", NpgsqlDbType.Array | NpgsqlDbType.Uuid, photoIds.ToArray());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new PhotoChange.Done();
    }

    public async Task<PhotoChange> RemoveAsync(Guid userId, Guid photoId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        if (!await LockAsync(connection, transaction, userId, cancellationToken))
        {
            return new PhotoChange.NotEligible();
        }

        await using (var own = new NpgsqlCommand(
            "SELECT EXISTS (SELECT FROM wecan.media_files WHERE id = @photo AND owner_id = @user)", connection,
            transaction))
        {
            own.Add("photo", NpgsqlDbType.Uuid, photoId);
            own.Add("user", NpgsqlDbType.Uuid, userId);
            if (!(bool)(await own.ExecuteScalarAsync(cancellationToken))!)
            {
                return new PhotoChange.UnknownPhoto();
            }
        }

        if (!await RemoveAsync(connection, transaction, photoId, RegistrationSql.Truncate(now), cancellationToken))
        {
            return new PhotoChange.UnknownPhoto();
        }

        await transaction.CommitAsync(cancellationToken);
        return new PhotoChange.Done();
    }

    public async Task<int> ForgetAsync(DateTimeOffset refusedBefore, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            DELETE FROM wecan.media_files
            WHERE (state = 4 OR (state = 3 AND decided_at < @before)) AND NOT wecan.is_reported_photo(id, owner_id)
            """);
        command.Add("before", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(refusedBefore));
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> DueForDeletionAsync(DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // A key noted by the deletion of a row carries the clock of the database, so the later of both clocks counts.
        await using var command = dataSource.CreateCommand("""
            SELECT storage_key FROM wecan.media_removals WHERE due_at <= greatest(@now, now())
            ORDER BY due_at LIMIT @most
            """);
        command.Add("now", NpgsqlDbType.TimestampTz, RegistrationSql.Truncate(now));
        command.Add("most", NpgsqlDbType.Integer, DeletedPerRun);
        var keys = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            keys.Add(reader.GetString(0));
        }

        return keys;
    }

    public async Task DeletedAsync(string storageKey, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await TakeOutAsync(connection, transaction: null, storageKey, cancellationToken);
    }

    private static PhotoChange Fits(List<Placed> placed, Guid? replaces) => replaces is { } old
        ? placed.Exists(photo => photo.Id == old) ? new PhotoChange.Done() : new PhotoChange.UnknownPhoto()
        : placed.Count < PhotoRules.PerProfile ? new PhotoChange.Done() : new PhotoChange.Full();

    private static short FirstFree(List<Placed> placed)
    {
        short position = 1;
        while (placed.Exists(photo => photo.Position == position))
        {
            position++;
        }

        return position;
    }

    private static async Task<bool> LockAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid userId,
        CancellationToken cancellationToken)
    {
        if (!await DiscoveryAccountSql.LockAsync(connection, transaction, userId, cancellationToken))
        {
            return false;
        }

        await using var command = new NpgsqlCommand("SELECT wecan.lock_photos(@user)", connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return true;
    }

    private static async Task<List<Placed>> PlacedAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid userId, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("""
            SELECT id, state, shows_face, position FROM wecan.media_files
            WHERE owner_id = @user AND purpose = 1 AND position IS NOT NULL ORDER BY position
            """, connection, transaction);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        var placed = new List<Placed>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            placed.Add(new Placed(reader.GetGuid(0), (PhotoState)reader.GetInt16(1), reader.GetBoolean(2),
                reader.GetInt16(3)));
        }

        return placed;
    }

    private static async Task<bool> RemoveAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        Guid photoId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("SELECT wecan.remove_photo(@photo, @now)", connection, transaction);
        command.Add("photo", NpgsqlDbType.Uuid, photoId);
        command.Add("now", NpgsqlDbType.TimestampTz, at);
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    private static async Task<bool> TakeOutAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        string storageKey, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand("DELETE FROM wecan.media_removals WHERE storage_key = @key",
            connection, transaction);
        command.Add("key", NpgsqlDbType.Text, storageKey);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }
}
