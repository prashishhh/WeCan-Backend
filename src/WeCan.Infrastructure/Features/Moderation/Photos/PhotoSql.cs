using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Moderation.Photos;
using WeCan.Domain.Features.Media;
using WeCan.Infrastructure.Features.Registration;

namespace WeCan.Infrastructure.Features.Moderation.Photos;

/// <summary>Reads the photos that staff see beside a photo, a report or an account.</summary>
internal static class PhotoSql
{
    /// <summary>The columns that <see cref="Read"/> expects, in this order.</summary>
    public const string Columns = "m.id, m.storage_key, m.state, m.shows_face";

    /// <summary>A person's profile photos that wait or are approved, in order.</summary>
    public static async Task<IReadOnlyList<StoredPhoto>> OfPersonAsync(NpgsqlConnection connection, Guid userId,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT {Columns} FROM wecan.media_files m
            WHERE m.owner_id = @user AND m.purpose = 1 AND m.state IN (1, 2)
            ORDER BY m.position NULLS LAST, m.uploaded_at, m.id
            """, connection);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        return await ReadAllAsync(command, cancellationToken);
    }

    /// <summary>
    /// The photos that reports about this person copied, also those taken away since. The cover of a community may be from
    /// one of its admins.
    /// </summary>
    public static async Task<IReadOnlyList<StoredPhoto>> OfCaseAsync(NpgsqlConnection connection, Guid userId,
        Guid[] photoIds, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"""
            SELECT {Columns} FROM wecan.media_files m
            WHERE (m.owner_id = @user OR m.purpose = 3) AND m.id = ANY(@photos)
            ORDER BY m.uploaded_at, m.id
            """, connection);
        command.Add("user", NpgsqlDbType.Uuid, userId);
        command.Add("photos", NpgsqlDbType.Array | NpgsqlDbType.Uuid, photoIds);
        return await ReadAllAsync(command, cancellationToken);
    }

    /// <summary>Reads a photo whose columns start here.</summary>
    public static StoredPhoto Read(NpgsqlDataReader reader, int start) => new(reader.GetGuid(start),
        reader.GetString(start + 1), (PhotoState)reader.GetInt16(start + 2), reader.GetBoolean(start + 3));

    private static async Task<List<StoredPhoto>> ReadAllAsync(NpgsqlCommand command,
        CancellationToken cancellationToken)
    {
        var photos = new List<StoredPhoto>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            photos.Add(Read(reader, 0));
        }

        return photos;
    }
}
