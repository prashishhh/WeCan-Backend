using WeCan.Application.Features.Notifications.Phones;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Notifications;

namespace WeCan.Application.Features.Notifications.RegisterPhone;

/// <summary>Lets alerts reach the phone the caller is using.</summary>
/// <remarks>
/// The app calls it at every start, once the person allowed alerts. The sign-in comes from the access token, so a phone
/// that is signed out gets nothing more, also when it could not say goodbye.
/// </remarks>
public sealed class RegisterPhoneHandler(ICurrentCaller caller, IPhones phones, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="installationId">The identifier that the app made when it was installed.</param>
    /// <param name="registrationId">What the push service calls this installation.</param>
    /// <param name="language">The language of the alerts: <c>en</c> or <c>ne</c>.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(Guid installationId, string? registrationId, string? language,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Refusal.Forbidden();
        }

        if (installationId == Guid.Empty)
        {
            return new Refusal.Invalid("installationId");
        }

        if (registrationId is not { Length: > 0 and <= AlertRules.LongestRegistration }
            || !registrationId.All(c => c is >= '!' and <= '~'))
        {
            return new Refusal.Invalid("registrationId");
        }

        AlertLanguage? spoken = language switch
        {
            "en" => AlertLanguage.English,
            "ne" => AlertLanguage.Nepali,
            _ => null
        };
        return spoken is null
            ? new Refusal.Invalid("language")
            : await phones.RegisterAsync(account.UserId,
                new Phone(installationId, account.SessionId, registrationId, spoken.Value), clock.GetUtcNow(),
                cancellationToken);
    }
}
