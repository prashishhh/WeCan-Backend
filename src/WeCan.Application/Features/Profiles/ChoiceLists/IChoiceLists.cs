using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Profiles.ChoiceLists;

/// <summary>
/// The lists a Discovery profile is filled in from. Every read answers null when the account may not use Discovery, so
/// no part of Discovery opens for a suspended account or one without a birth date.
/// </summary>
public interface IChoiceLists
{
    /// <summary>The interests on offer, by English name.</summary>
    Task<IReadOnlyList<Choice>?> InterestsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>The languages on offer, by English name.</summary>
    Task<IReadOnlyList<Choice>?> LanguagesAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>What people do together, by English name. WE CAN NOW and Activities share the list.</summary>
    Task<IReadOnlyList<Choice>?> ActivityCategoriesAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// The cities and municipalities whose English or Nepali name, or district, contains the text. Names that start
    /// with it come first, larger cities before smaller ones, and at most <see cref="AreaQuery.ResultLimit"/> in all.
    /// </summary>
    Task<IReadOnlyList<AreaChoice>?> SearchAreasAsync(Guid userId, AreaQuery query,
        CancellationToken cancellationToken);
}

/// <summary>One value on a list.</summary>
/// <param name="Code">The stable code a profile stores.</param>
/// <param name="Name">The English name.</param>
/// <param name="NameNe">The Nepali name.</param>
public sealed record Choice(string Code, string Name, string NameNe);

/// <summary>One city or municipality. Its centre is never included.</summary>
/// <param name="Code">The stable code a profile stores.</param>
/// <param name="Name">The English name.</param>
/// <param name="NameNe">The Nepali name.</param>
/// <param name="Type">
/// <c>metropolitan_city</c>, <c>sub_metropolitan_city</c>, <c>municipality</c> or <c>rural_municipality</c>.
/// </param>
/// <param name="District">The English name of its district, which tells apart areas with the same name.</param>
/// <param name="DistrictNe">The Nepali name of its district.</param>
/// <param name="Province">The English name of its province.</param>
/// <param name="ProvinceNe">The Nepali name of its province.</param>
public sealed record AreaChoice(string Code, string Name, string NameNe, string Type, string District,
    string DistrictNe, string Province, string ProvinceNe);
