namespace WeCan.Domain.Features.Registration;

/// <summary>
/// The daily cap on paid messages, such as WhatsApp verification codes, and the points at which the owner is alerted.
/// </summary>
/// <remarks>
/// The owner sets the cap before paid sending is turned on. Alerts fire once each at 50%, 80% and 100% of the cap.
/// Once the cap is used up, paid sends stop until the window ends.
/// </remarks>
public static class MessageBudget
{
    /// <summary>How long one budget window lasts. A window starts with its first counted message.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(1);

    /// <summary>The percentages of the cap at which an alert is raised, in ascending order.</summary>
    public static IReadOnlyList<int> AlertPercentages { get; } = [50, 80, 100];

    /// <summary>
    /// Returns the alert percentage that the given message reaches, or null when it reaches none. Each percentage is
    /// reached by exactly one message in a window, so each alert fires once.
    /// </summary>
    /// <param name="messageNumber">The message's position in the current window, starting at 1.</param>
    /// <param name="dailyLimit">The cap, at least 1.</param>
    /// <remarks>
    /// With a small cap several percentages can fall on the same message. The highest one is returned, because it
    /// is the one that matters to the owner.
    /// </remarks>
    public static int? AlertReachedBy(int messageNumber, int dailyLimit)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(dailyLimit, 1);
        for (var index = AlertPercentages.Count - 1; index >= 0; index--)
        {
            var percentage = AlertPercentages[index];
            if (messageNumber == Threshold(percentage, dailyLimit))
            {
                return percentage;
            }
        }

        return null;
    }

    // The first message at or above the percentage, rounded up so an alert never fires early.
    private static int Threshold(int percentage, int dailyLimit) =>
        (int)Math.Max(1, ((long)dailyLimit * percentage + 99) / 100);
}
