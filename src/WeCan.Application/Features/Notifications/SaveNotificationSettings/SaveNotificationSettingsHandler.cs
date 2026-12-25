using WeCan.Application.Features.Notifications.Phones;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;

namespace WeCan.Application.Features.Notifications.SaveNotificationSettings;

/// <summary>Saves which alerts the caller wants on their phones. The list in the app stays complete.</summary>
public sealed class SaveNotificationSettingsHandler(ICurrentCaller caller, IPhones phones, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">Every switch. None has a default, so an older app cannot switch one on unnoticed.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(SaveNotificationSettingsCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Refusal.Forbidden();
        }

        if (command is not
            {
                Messages: { } messages, Requests: { } requests, Invitations: { } invitations, Answers: { } answers,
                Changes: { } changes, Reminders: { } reminders
            })
        {
            return new Refusal.Invalid(command.Missing);
        }

        return await phones.SaveSettingsAsync(account.UserId,
            new AlertSettings(messages, requests, invitations, answers, changes, reminders), clock.GetUtcNow(),
            cancellationToken);
    }
}
