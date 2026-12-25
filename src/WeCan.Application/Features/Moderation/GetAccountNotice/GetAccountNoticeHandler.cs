using WeCan.Application.Features.Moderation.Notices;
using WeCan.Application.Features.Users.GetCurrentUser;

namespace WeCan.Application.Features.Moderation.GetAccountNotice;

/// <summary>Shows the caller a warning, or what staff removed and which rule it broke.</summary>
public sealed class GetAccountNoticeHandler(ICurrentCaller caller, IAccountNotices notices)
{
    /// <summary>Runs the operation for the current caller.</summary>
    public async Task<GetAccountNoticeResult> HandleAsync(Guid noticeId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new GetAccountNoticeResult.Forbidden();
        }

        return await notices.FindAsync(account.UserId, noticeId, cancellationToken) switch
        {
            AccountNoticeReading.Found found => new GetAccountNoticeResult.Found(found.Notice),
            AccountNoticeReading.NotFound => new GetAccountNoticeResult.NotFound(),
            AccountNoticeReading.NotEligible => new GetAccountNoticeResult.NotEligible(),
            _ => throw new InvalidOperationException("Unexpected notice outcome.")
        };
    }
}
