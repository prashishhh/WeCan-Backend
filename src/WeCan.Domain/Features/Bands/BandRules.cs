namespace WeCan.Domain.Features.Bands;

/// <summary>What the app may say about a band.</summary>
public static class BandRules
{
    /// <summary>The longest firmware version. The database holds the same limit.</summary>
    public const int FirmwareVersionMaxLength = 40;

    /// <summary>The models WeCan supports. The meaning of a reading depends on the model.</summary>
    public static IReadOnlyList<string> Models { get; } = ["hk50"];

    /// <summary>Whether WeCan supports the model.</summary>
    /// <param name="model">The model, in lower case.</param>
    public static bool IsKnownModel(string? model) => model is not null && Models.Contains(model, StringComparer.Ordinal);

    /// <summary>
    /// Whether the text looks like a firmware version: letters, digits, dots, hyphens and underscores. Nothing else is
    /// kept, so the field cannot carry a name or a message.
    /// </summary>
    /// <param name="version">The version as the band reports it.</param>
    public static bool IsFirmwareVersion(string version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return version.Length is > 0 and <= FirmwareVersionMaxLength
            && version.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');
    }
}
