using System.Globalization;
using System.Text;

namespace WeCan.Domain.Features.Registration;

/// <summary>Validated draft details. A public display name always requires a separate, explicit choice.</summary>
public sealed class PersonalDetails
{
    /// <summary>The longest display name, counted in visible characters.</summary>
    public const int DisplayNameMaxLength = 50;

    private PersonalDetails(string fullName, string displayName, DateOnly dateOfBirth)
    {
        FullName = fullName;
        DisplayName = displayName;
        DateOfBirth = dateOfBirth;
    }

    public string FullName { get; }
    public string DisplayName { get; }
    public DateOnly DateOfBirth { get; }

    /// <summary>Checks eligibility against the server's UTC date without storing a calculated age.</summary>
    public static bool IsUnderage(DateOnly birthDate, DateOnly today)
    {
        // Subtract from today so a leap-day birthday falls on March 1 in a non-leap year.
        return birthDate <= today && birthDate > today.AddYears(-18);
    }

    /// <summary>Returns null for invalid input. Neither name is inferred from the other or truncated.</summary>
    public static PersonalDetails? TryCreate(string? fullName, string? displayName, DateOnly birthDate, DateOnly today)
    {
        // The PostgreSQL provider maps DateOnly.MinValue to negative infinity.
        if (birthDate == DateOnly.MinValue || birthDate > today || IsUnderage(birthDate, today)
            || NormalizeName(fullName, 150) is not { } full || NormalizeName(displayName, DisplayNameMaxLength) is not { } display)
        {
            return null;
        }

        return new PersonalDetails(full, display, birthDate);
    }

    /// <summary>
    /// Applies the display name rules of registration (1–50 visible characters, no invisible or directional controls)
    /// to a later change of the name. Returns null for invalid input.
    /// </summary>
    public static string? NormalizeDisplayName(string? input) => NormalizeName(input, DisplayNameMaxLength);

    private static string? NormalizeName(string? input, int limit)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return null;
        }

        var name = input.Trim();
        var visible = false;
        foreach (var rune in name.EnumerateRunes())
        {
            // Allow internal script and emoji joiners, but reject directional overrides and invisible padding.
            if (rune.Value is 0x200C or 0x200D)
            {
                if (!visible)
                {
                    return null;
                }

                continue;
            }

            switch (Rune.GetUnicodeCategory(rune))
            {
                case UnicodeCategory.Control:
                case UnicodeCategory.Format:
                case UnicodeCategory.LineSeparator:
                case UnicodeCategory.ParagraphSeparator:
                case UnicodeCategory.OtherNotAssigned:
                    return null;
                case UnicodeCategory.NonSpacingMark:
                case UnicodeCategory.EnclosingMark:
                case UnicodeCategory.SpacingCombiningMark:
                case UnicodeCategory.SpaceSeparator:
                    break;
                default:
                    if (rune == Rune.ReplacementChar || rune.Value is 0x115F or 0x1160 or 0x2800 or 0x3164 or 0xFFA0)
                    {
                        return null;
                    }

                    visible = true;
                    break;
            }
        }

        if (!visible || name[^1] is '\u200C' or '\u200D')
        {
            return null;
        }

        var normalized = name.Normalize(NormalizationForm.FormC);
        return new StringInfo(normalized).LengthInTextElements <= limit ? normalized : null;
    }
}
