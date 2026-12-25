namespace WeCan.Domain.Features.Moderation;

/// <summary>What is kept about a banned person after their account is gone, and for how long (decision C41).</summary>
/// <remarks>
/// Only keyed codes of verified contacts are kept, never a contact. A match never bans anybody: it stops a sign-up until
/// a manager looked at it, or leaves a note for staff when only a phone number matches.
/// </remarks>
public static class BanRecordRules
{
    /// <summary>How many months the codes are kept after the deletion completed, unless configured otherwise.</summary>
    public const int DefaultKeptForMonths = 24;

    /// <summary>The longest time that can be configured.</summary>
    public const int MaxKeptForMonths = 60;

    /// <summary>
    /// How many months a closed report and an ended suspension or ban are kept. A ban in force on a deleted account
    /// counts from the deletion.
    /// </summary>
    public const int RecordsKeptForMonths = 24;

    /// <summary>After a refused review, the person can ask again after this time.</summary>
    public static readonly TimeSpan AskAgainAfter = TimeSpan.FromDays(30);

    /// <summary>Whether a match stops a sign-up. A phone number alone never does.</summary>
    public static bool StopsSignUp(IEnumerable<BanIdentifierKind> matched) =>
        matched.Any(kind => kind != BanIdentifierKind.Phone);

    /// <summary>The stable code of a contact.</summary>
    public static string Code(BanIdentifierKind kind) => kind switch
    {
        BanIdentifierKind.Google => "google",
        BanIdentifierKind.Apple => "apple",
        BanIdentifierKind.Email => "email",
        BanIdentifierKind.Phone => "phone",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown contact.")
    };

    /// <summary>The stable code of a review's state, which the person who signs up sees.</summary>
    public static string Code(SignUpReviewState state) => state switch
    {
        SignUpReviewState.None => "none",
        SignUpReviewState.Waiting => "waiting",
        SignUpReviewState.Refused => "refused",
        _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown review state.")
    };

    /// <summary>The answer with this code, or null.</summary>
    public static SignUpReviewAnswer? Answer(string? code) => code switch
    {
        "different_person" => SignUpReviewAnswer.DifferentPerson,
        "match_stays" => SignUpReviewAnswer.MatchStays,
        "ban_ends" => SignUpReviewAnswer.BanEnds,
        _ => null
    };
}
