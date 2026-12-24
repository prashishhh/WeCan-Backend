namespace WeCan.Domain.Features.Profiles;

/// <summary>The stable codes that name each <see cref="Intent"/> outside the database.</summary>
public static class IntentCodes
{
    /// <summary>The code of an intent.</summary>
    public static string Code(Intent intent) => intent switch
    {
        Intent.Friendship => "friendship",
        Intent.Socializing => "socializing",
        Intent.Activities => "activities",
        Intent.Study => "study",
        Intent.Fitness => "fitness",
        Intent.Exploration => "exploration",
        Intent.ProfessionalNetworking => "professional_networking",
        _ => throw new ArgumentOutOfRangeException(nameof(intent), intent, "Unknown intent.")
    };

    /// <summary>The intent with exactly this code, or null for any other text.</summary>
    public static Intent? Parse(string? code)
    {
        foreach (var intent in Enum.GetValues<Intent>())
        {
            if (string.Equals(Code(intent), code, StringComparison.Ordinal))
            {
                return intent;
            }
        }

        return null;
    }
}
