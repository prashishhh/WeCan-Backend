using Npgsql;
using WeCan.Application.Features.Media.Storage;

namespace WeCan.Infrastructure.Features.Media;

/// <summary>
/// Reads the photo beside a person's name from the <c>shown_photos</c> view, which holds approved photos only.
/// </summary>
internal static class ShownPhoto
{
    /// <summary>The query for the main photo of the account in a column of the query around it.</summary>
    /// <remarks>
    /// OFFSET 0 makes PostgreSQL read the view person by person. It would otherwise build it for everybody before the
    /// join.
    /// </remarks>
    public static string MainOf(string column) =>
        $"SELECT p.storage_key FROM wecan.shown_photos p WHERE p.owner_id = {column} AND p.is_main OFFSET 0";

    /// <summary>The address of the photo whose storage key is in this column, or null when there is none.</summary>
    public static PhotoLinks? Read(NpgsqlDataReader reader, int column, IPhotoStorage storage) =>
        reader.IsDBNull(column) ? null : storage.Links(reader.GetString(column));
}
