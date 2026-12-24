using Npgsql;
using WeCan.Application.Features.Profiles.ChoiceLists;
using WeCan.Domain.Features.Profiles;

namespace WeCan.Infrastructure.Features.Profiles.ChoiceLists;

/// <summary>Reads one row of the <c>area_choices</c> view, for the search and for a profile's own area.</summary>
internal static class AreaRow
{
    /// <summary>The columns <see cref="Read"/> expects, in order, from the view under the alias <c>a</c>.</summary>
    public const string Columns =
        "a.code, a.name_en, a.name_ne, a.kind, a.district_en, a.district_ne, a.province_en, a.province_ne";

    /// <summary>Reads an area whose columns start at the given position.</summary>
    public static AreaChoice Read(NpgsqlDataReader reader, int start) => new(reader.GetString(start),
        reader.GetString(start + 1), reader.GetString(start + 2), Type((AreaKind)reader.GetInt16(start + 3)),
        reader.GetString(start + 4), reader.GetString(start + 5), reader.GetString(start + 6),
        reader.GetString(start + 7));

    private static string Type(AreaKind kind) => kind switch
    {
        AreaKind.MetropolitanCity => "metropolitan_city",
        AreaKind.SubMetropolitanCity => "sub_metropolitan_city",
        AreaKind.Municipality => "municipality",
        AreaKind.RuralMunicipality => "rural_municipality",
        _ => throw new InvalidOperationException("Only a city or municipality can be chosen.")
    };
}
