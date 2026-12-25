using WeCan.Application.Features.Profiles.ChoiceLists;

namespace WeCan.Api.Features.Profiles;

/// <summary>One city or municipality of Nepal.</summary>
/// <param name="Code">The stable code a profile stores.</param>
/// <param name="Name">The English name.</param>
/// <param name="NameNe">The Nepali name.</param>
/// <param name="Type">metropolitan_city, sub_metropolitan_city, municipality or rural_municipality.</param>
/// <param name="District">The English name of its district, which tells apart areas with the same name.</param>
/// <param name="DistrictNe">The Nepali name of its district.</param>
/// <param name="Province">The English name of its province.</param>
/// <param name="ProvinceNe">The Nepali name of its province.</param>
public sealed record AreaResponse(string Code, string Name, string NameNe, string Type, string District,
    string DistrictNe, string Province, string ProvinceNe)
{
    /// <summary>Maps the application's area to the contract.</summary>
    internal static AreaResponse From(AreaChoice area) => new(area.Code, area.Name, area.NameNe, area.Type,
        area.District, area.DistrictNe, area.Province, area.ProvinceNe);
}
