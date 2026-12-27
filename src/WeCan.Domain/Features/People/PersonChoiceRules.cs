namespace WeCan.Domain.Features.People;

/// <summary>Codes, limits and times of the choices about cards (decision C49).</summary>
public static class PersonChoiceRules
{
    /// <summary>The most people somebody wants to connect with in one <see cref="Window"/>.</summary>
    public const int ConnectsPerWindow = 50;

    /// <summary>
    /// The most choices of both kinds in one <see cref="Window"/>. Nobody who looks at the cards reaches it, and it keeps
    /// a program from going through everybody.
    /// </summary>
    public const int ChoicesPerWindow = 500;

    /// <summary>The time a choice counts towards the limits, also after it was taken back.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(24);

    /// <summary>
    /// How long a card stays away after "not now", after the caller declined a request of that person, and after a
    /// connection between the two ended.
    /// </summary>
    public static readonly TimeSpan NotNowFor = TimeSpan.FromDays(30);

    /// <summary>
    /// How long a wish to connect waits for the other person. It ends, so nobody is connected through something they chose
    /// long ago.
    /// </summary>
    public static readonly TimeSpan ConnectFor = TimeSpan.FromDays(90);

    /// <summary>How long a choice counts.</summary>
    public static TimeSpan Lifetime(PersonChoice choice) => choice switch
    {
        PersonChoice.NotNow => NotNowFor,
        PersonChoice.Connect => ConnectFor,
        _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, "Unknown choice.")
    };

    /// <summary>The choice behind a code, or null when there is none. Codes are lowercase.</summary>
    public static PersonChoice? Parse(string? code) => code switch
    {
        "not_now" => PersonChoice.NotNow,
        "connect" => PersonChoice.Connect,
        _ => null
    };
}
