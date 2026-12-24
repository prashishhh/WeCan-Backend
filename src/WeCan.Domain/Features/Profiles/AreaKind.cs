namespace WeCan.Domain.Features.Profiles;

/// <summary>The kind of an area. Values match <c>areas.kind</c> and are never renumbered.</summary>
/// <remarks>People choose a local level: any kind from <see cref="MetropolitanCity"/> on.</remarks>
public enum AreaKind
{
    /// <summary>One of the seven provinces.</summary>
    Province = 1,

    /// <summary>One of the 77 districts.</summary>
    District = 2,

    /// <summary>A metropolitan city (महानगरपालिका).</summary>
    MetropolitanCity = 3,

    /// <summary>A sub-metropolitan city (उपमहानगरपालिका).</summary>
    SubMetropolitanCity = 4,

    /// <summary>A municipality (नगरपालिका).</summary>
    Municipality = 5,

    /// <summary>A rural municipality (गाउँपालिका).</summary>
    RuralMunicipality = 6
}
