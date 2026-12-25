using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.BannedWords;

/// <summary>
/// The banned word list as staff edit it, on the moderation role. A change reaches every server within a minute and
/// applies to texts saved from then on. Texts that are already public stay.
/// </summary>
public interface IBannedWordEditor
{
    /// <summary>The words in use, by language and then by word.</summary>
    Task<IReadOnlyList<ListedWord>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Adds a word. Returns false when it is on the list already.</summary>
    Task<bool> AddAsync(BannedWord word, StaffDecision decision, CancellationToken cancellationToken);

    /// <summary>Takes a word off the list. Returns false when it is not on it.</summary>
    Task<bool> RemoveAsync(BannedWord word, StaffDecision decision, CancellationToken cancellationToken);
}

/// <summary>One word of the list.</summary>
/// <param name="Text">The word or phrase.</param>
/// <param name="Language"><c>en</c> or <c>ne</c>.</param>
public sealed record ListedWord(string Text, string Language);
