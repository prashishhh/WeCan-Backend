namespace WeCan.Domain.Features.Bands;

/// <summary>
/// The two permissions a fitness band needs. Each is asked for on its own and can be withdrawn at any time. Values match
/// <c>band_permissions.kind</c>.
/// </summary>
public enum BandConsent
{
    /// <summary>WeCan may keep and work with health data, such as heart rate and sleep.</summary>
    HealthData = 1,

    /// <summary>The app may collect readings from the band.</summary>
    Collection = 2
}

/// <summary>The stable codes of <see cref="BandConsent"/>, in the contract and as consent document types.</summary>
public static class BandConsentCodes
{
    private static readonly (BandConsent Permission, string Code)[] Codes =
        [(BandConsent.HealthData, "health_data"), (BandConsent.Collection, "band_collection")];

    /// <summary>Every permission, in the order the app asks for them.</summary>
    public static IReadOnlyList<BandConsent> All { get; } = [.. Codes.Select(item => item.Permission)];

    /// <summary>The code of a permission.</summary>
    /// <param name="permission">The permission.</param>
    public static string Code(BandConsent permission) =>
        Codes.Single(item => item.Permission == permission).Code;

    /// <summary>Reads a code, or returns null when there is no such permission.</summary>
    /// <param name="code">The code, exactly as the contract spells it.</param>
    public static BandConsent? Parse(string? code)
    {
        foreach (var item in Codes)
        {
            if (string.Equals(item.Code, code, StringComparison.Ordinal))
            {
                return item.Permission;
            }
        }

        return null;
    }
}
