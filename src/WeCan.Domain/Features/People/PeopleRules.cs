namespace WeCan.Domain.Features.People;

/// <summary>How People orders its list, and how it tells a distance (Discovery requirements section 5).</summary>
/// <remarks>
/// The parts add up to one. They are an internal order and never shown, because a number beside a person would look like
/// a judgement of them.
/// </remarks>
public static class PeopleRules
{
    /// <summary>The part of the caller's interests that the person shares.</summary>
    public const double InterestsWeight = 0.35;

    /// <summary>The part of the wanted intents that the person has.</summary>
    public const double IntentsWeight = 0.30;

    /// <summary>How near the person's area is.</summary>
    public const double AreaWeight = 0.20;

    /// <summary>How lately the person changed their profile.</summary>
    public const double FreshnessWeight = 0.15;

    /// <summary>The distance at which nearness counts half.</summary>
    public const double HalfwayKilometres = 50;

    /// <summary>The age of a profile, in days, at which freshness counts half.</summary>
    public const double HalfwayDays = 30;

    /// <summary>
    /// How many profiles an account opens in one window. Nobody who looks around reaches it, and copying everybody takes
    /// long enough to be noticed (decision C39).
    /// </summary>
    public const int ProfilesPerWindow = 100;

    /// <summary>
    /// How many pages of the list an account reads in one window. A card already tells a name, an age and a photo, so
    /// the list is limited as well.
    /// </summary>
    public const int PagesPerWindow = 60;

    /// <summary>The window of <see cref="ProfilesPerWindow"/> and <see cref="PagesPerWindow"/>.</summary>
    public static readonly TimeSpan ProfileWindow = TimeSpan.FromHours(1);

    private const int Step = 10;

    /// <summary>
    /// The distance between two areas as others read it: whole tens of kilometres and at least ten, so it stays the
    /// rough distance between two cities.
    /// </summary>
    /// <param name="kilometres">The distance between the centres of two different areas.</param>
    public static int ShownDistance(double kilometres) =>
        Math.Max(Step, (int)Math.Round(kilometres / Step, MidpointRounding.AwayFromZero) * Step);
}
