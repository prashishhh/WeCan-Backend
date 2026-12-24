using WeCan.Domain.Features.Profiles;

namespace WeCan.Application.Features.Profiles.DiscoveryProfiles;

/// <summary>The stable codes that tell the app which required fields are still empty.</summary>
internal static class ProfileFieldCodes
{
    /// <summary>The codes of the given fields, in the same order.</summary>
    public static IReadOnlyList<string> Codes(IEnumerable<ProfileField> fields) => [.. fields.Select(Code)];

    private static string Code(ProfileField field) => field switch
    {
        ProfileField.Intents => "intents",
        ProfileField.Interests => "interests",
        ProfileField.Area => "area",
        ProfileField.Bio => "bio",
        ProfileField.Photo => "photo",
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, "Unknown profile field.")
    };
}
