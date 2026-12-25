using WeCan.Application.Features.Notifications.Phones;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;

namespace WeCan.Application.Features.Notifications.GetNotificationSettings;

/// <summary>Shows which alerts the caller wants on their phones.</summary>
public sealed class GetNotificationSettingsHandler(ICurrentCaller caller, IPhones phones)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<AlertSettings>> HandleAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Outcome<AlertSettings>.Refused(new Refusal.Forbidden());
        }

        return await phones.GetSettingsAsync(account.UserId, cancellationToken) is { } settings
            ? new Outcome<AlertSettings>.Done(settings)
            : new Outcome<AlertSettings>.Refused(new Refusal.NotEligible());
    }
}
