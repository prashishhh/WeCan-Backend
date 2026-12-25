using WeCan.Application.Outcomes;
using WeCan.Domain.Text;

namespace WeCan.Application.Features.Safety.PublicText;

/// <summary>Checks the texts of a plan, group or listing, which strangers read.</summary>
public sealed class PublicTextCheck(IPublicTextFilter filter)
{
    /// <summary>
    /// The refusal of the first text that holds contact details or a banned word, or null when all may be saved.
    /// </summary>
    /// <param name="texts">The cleaned texts by the name of their field. An empty one is passed over.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task<Refusal?> FindAsync(IReadOnlyList<(string Field, string? Text)> texts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(texts);
        foreach (var (field, text) in texts)
        {
            if (text is not null && ContactDetails.AreIn(text))
            {
                return new Refusal.ContactDetails(field);
            }
        }

        foreach (var (field, text) in texts)
        {
            if (text is not null && await FindBannedWordAsync(field, text, cancellationToken) is { } refusal)
            {
                return refusal;
            }
        }

        return null;
    }

    /// <summary>
    /// The refusal of a text that holds a banned word, or null when it may be saved. For what people write to a group,
    /// where links and contact details are allowed.
    /// </summary>
    /// <param name="field">The name of the field.</param>
    /// <param name="text">The cleaned text.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    public async Task<Refusal?> FindBannedWordAsync(string field, string text, CancellationToken cancellationToken) =>
        await filter.AllowsAsync(text, cancellationToken) ? null : new Refusal.TextNotAllowed(field);
}
