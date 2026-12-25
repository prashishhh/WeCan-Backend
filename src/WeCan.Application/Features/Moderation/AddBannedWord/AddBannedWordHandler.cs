using WeCan.Application.Features.Moderation.BannedWords;
using WeCan.Application.Features.Moderation.Decisions;
using WeCan.Application.Features.Staff.Sessions;
using WeCan.Domain.Features.Moderation;

namespace WeCan.Application.Features.Moderation.AddBannedWord;

/// <summary>Adds a word or phrase to the banned word list.</summary>
public sealed class AddBannedWordHandler(ICurrentStaff caller, IBannedWordEditor words, TimeProvider clock)
{
    /// <summary>Runs the operation.</summary>
    public async Task<BannedWordResult> HandleAsync(string? word, string? language, string? reason,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetAccess() is not { } access)
        {
            return new BannedWordResult.Forbidden();
        }

        if (language is not ("en" or "ne"))
        {
            return new BannedWordResult.Invalid("language");
        }

        if (BannedWord.TryCreate(word, language) is not { } entry)
        {
            return new BannedWordResult.Invalid("word");
        }

        if (StaffDecision.TryCreate(access, reason, clock.GetUtcNow()) is not { } decision)
        {
            return new BannedWordResult.Invalid("reason");
        }

        return await words.AddAsync(entry, decision, cancellationToken)
            ? new BannedWordResult.Changed() : new BannedWordResult.AlreadyListed();
    }
}
