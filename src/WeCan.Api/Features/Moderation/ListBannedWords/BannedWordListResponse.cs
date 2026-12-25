using WeCan.Application.Features.Moderation.BannedWords;

namespace WeCan.Api.Features.Moderation.ListBannedWords;

/// <summary>The banned word list.</summary>
/// <param name="Items">By language and then by word.</param>
public sealed record BannedWordListResponse(IReadOnlyList<BannedWordResponse> Items)
{
    /// <summary>Maps the application's list to the contract.</summary>
    internal static BannedWordListResponse From(IReadOnlyList<ListedWord> words) =>
        new([.. words.Select(word => new BannedWordResponse(word.Text, word.Language))]);
}

/// <summary>One banned word or phrase.</summary>
/// <param name="Word">In lowercase. It matches every letter case and spacing.</param>
/// <param name="Language">en or ne.</param>
public sealed record BannedWordResponse(string Word, string Language);
