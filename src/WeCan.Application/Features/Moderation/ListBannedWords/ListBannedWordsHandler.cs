using WeCan.Application.Features.Moderation.BannedWords;
using WeCan.Application.Features.Staff.Sessions;

namespace WeCan.Application.Features.Moderation.ListBannedWords;

/// <summary>Shows the banned word list.</summary>
public sealed class ListBannedWordsHandler(ICurrentStaff caller, IBannedWordEditor words)
{
    /// <summary>Runs the operation. Returns null when the caller is not on the team.</summary>
    public async Task<IReadOnlyList<ListedWord>?> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return caller.GetAccess() is null ? null : await words.ListAsync(cancellationToken);
    }
}
