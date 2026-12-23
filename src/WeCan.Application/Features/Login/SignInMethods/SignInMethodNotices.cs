using WeCan.Application.Features.Login.SignIn;
using WeCan.Domain.Features.Login;

namespace WeCan.Application.Features.Login.SignInMethods;

/// <summary>
/// Sends the email notice of a linked or removed provider, so that a change the account holder did not make is seen
/// on the channel they already trust.
/// </summary>
/// <remarks>
/// The change is committed before the notice is sent, so the notice goes out even if the caller has gone. A failed
/// send is only not recorded; it never undoes the change.
/// </remarks>
public sealed class SignInMethodNotices(ISignInMethodEmailSender emails, ILoginEvents events)
{
    /// <summary>Sends the notice to <paramref name="email"/>, when the account has an address.</summary>
    /// <param name="userId">The account.</param>
    /// <param name="email">The account's email address, or null for an account without one.</param>
    /// <param name="provider">The provider linked or removed.</param>
    /// <param name="linked">True for a new link, false for a removed one.</param>
    /// <param name="changedAt">When the change was committed.</param>
    public async Task SendAsync(Guid userId, string? email, ExternalProvider provider, bool linked,
        DateTimeOffset changedAt)
    {
        if (email is not null && await emails.SendSignInMethodChangedAsync(email,
                ExternalSignInRules.StoredName(provider), linked, changedAt, CancellationToken.None))
        {
            await events.RecordAsync(LoginEvents.SignInMethodNotified, userId, changedAt, CancellationToken.None);
        }
    }
}
