using WeCan.Application.Features.Notifications.QuietTimes;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;

namespace WeCan.Application.Features.Notifications.GetQuietHours;

/// <summary>Shows when the caller's phones stay silent.</summary>
public sealed class GetQuietHoursHandler(ICurrentCaller caller, IQuietTimes quietTimes)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<QuietTime>> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Outcome<QuietTime>.Refused(new Refusal.Forbidden());
        }

        return await quietTimes.GetAsync(account.UserId, cancellationToken) is { } quiet
            ? new Outcome<QuietTime>.Done(quiet)
            : new Outcome<QuietTime>.Refused(new Refusal.NotEligible());
    }
}
