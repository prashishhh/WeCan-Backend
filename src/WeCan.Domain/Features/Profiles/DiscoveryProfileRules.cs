namespace WeCan.Domain.Features.Profiles;

/// <summary>
/// Rules for the Discovery profile (Discovery requirements sections 4 and 19): how many values each list takes, and
/// what must be filled in before others can see the profile.
/// </summary>
public static class DiscoveryProfileRules
{
    /// <summary>The most interests a profile lists.</summary>
    public const int InterestsMax = 10;

    /// <summary>The most languages a profile lists.</summary>
    public const int LanguagesMax = 5;

    /// <summary>The longest code of an area, interest or language.</summary>
    public const int ChoiceCodeMaxLength = 60;

    /// <summary>
    /// Whether a text has the form of a choice code: lowercase ASCII letters and digits in groups joined by single
    /// hyphens. Whether the choice exists is decided by the database.
    /// </summary>
    public static bool IsChoiceCode(string? code)
    {
        if (string.IsNullOrEmpty(code) || code.Length > ChoiceCodeMaxLength || code[0] == '-' || code[^1] == '-')
        {
            return false;
        }

        for (var i = 0; i < code.Length; i++)
        {
            if (!char.IsAsciiLetterLower(code[i]) && !char.IsAsciiDigit(code[i])
                && (code[i] != '-' || code[i - 1] == '-'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The required fields that are still empty, in the order the app asks for them.</summary>
    public static IReadOnlyList<ProfileField> Missing(bool hasIntents, bool hasInterests, bool hasArea, bool hasBio,
        bool hasApprovedPhoto)
    {
        var missing = new List<ProfileField>();
        Require(hasIntents, ProfileField.Intents);
        Require(hasInterests, ProfileField.Interests);
        Require(hasArea, ProfileField.Area);
        Require(hasBio, ProfileField.Bio);
        Require(hasApprovedPhoto, ProfileField.Photo);
        return missing;

        void Require(bool filled, ProfileField field)
        {
            if (!filled)
            {
                missing.Add(field);
            }
        }
    }
}
