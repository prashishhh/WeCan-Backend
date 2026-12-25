using Npgsql;
using WeCan.Application.Features.Media.Covers;
using WeCan.Application.Features.Media.Storage;
using WeCan.Domain.Features.Media;

namespace WeCan.Infrastructure.Features.Media.Covers;

/// <summary>Reads covers from the <c>covers</c> view, beside the event or community they belong to.</summary>
internal static class CoverSql
{
    /// <summary>The query for the cover that others see, of the event or community in a column of the query around it.</summary>
    public static string ShownOf(string column) =>
        $"SELECT v.storage_key FROM wecan.covers v WHERE v.subject_id = {column} AND v.state = 2";

    /// <summary>The columns <see cref="ReadNew"/> expects, from <see cref="NewOf"/>.</summary>
    public const string NewColumns = "w.state, w.storage_key, w.refusal";

    /// <summary>
    /// The join <c>w</c> of the cover that waits or was refused. The condition says who may see it.
    /// </summary>
    public static string NewOf(string column, string condition) =>
        $"LEFT JOIN wecan.covers w ON w.subject_id = {column} AND w.state IN (1, 3) AND {condition}";

    /// <summary>Reads the cover that waits or was refused, or null.</summary>
    public static NewCover? ReadNew(NpgsqlDataReader reader, int start, IPhotoStorage storage) =>
        reader.IsDBNull(start)
            ? null
            : new NewCover((PhotoState)reader.GetInt16(start),
                reader.IsDBNull(start + 2) ? null : (PhotoRefusal)reader.GetInt16(start + 2),
                storage.Links(reader.GetString(start + 1)));
}
