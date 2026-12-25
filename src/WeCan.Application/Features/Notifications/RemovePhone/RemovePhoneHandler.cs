using WeCan.Application.Features.Notifications.Phones;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;

namespace WeCan.Application.Features.Notifications.RemovePhone;

/// <summary>Stops the alerts on one phone of the caller, and forgets it.</summary>
/// <remarks>An account that may no longer use Discovery can do this too.</remarks>
public sealed class RemovePhoneHandler(ICurrentCaller caller, IPhones phones)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="installationId">The identifier that the app made when it was installed.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid installationId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Refusal.Forbidden();
        }

        await phones.RemoveAsync(account.UserId, installationId, cancellationToken);
        return null;
    }
}
