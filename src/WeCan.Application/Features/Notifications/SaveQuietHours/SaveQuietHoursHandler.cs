using WeCan.Application.Features.Notifications.QuietTimes;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Notifications;
using WeCan.Domain.Features.Plans;

namespace WeCan.Application.Features.Notifications.SaveQuietHours;

/// <summary>Saves when the caller's phones stay silent. The list in the app stays complete.</summary>
public sealed class SaveQuietHoursHandler(ICurrentCaller caller, IQuietTimes quietTimes, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">All four values, also when the hours are switched off.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Refusal?> HandleAsync(SaveQuietHoursCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Refusal.Forbidden();
        }

        if (command.IsOn is not { } isOn)
        {
            return new Refusal.Invalid("isOn");
        }

        if (QuietHours.ParseTime(command.From) is not { } from)
        {
            return new Refusal.Invalid("from");
        }

        // Equal times could mean no quiet at all or a whole day of it.
        if (QuietHours.ParseTime(command.Until) is not { } until || until == from)
        {
            return new Refusal.Invalid("until");
        }

        if (!TimeZoneNames.IsKnown(command.TimeZone))
        {
            return new Refusal.Invalid("timeZone");
        }

        return await quietTimes.SaveAsync(account.UserId,
            new QuietTime(isOn, new QuietHours(from, until, command.TimeZone!)), clock.GetUtcNow(), cancellationToken);
    }
}
