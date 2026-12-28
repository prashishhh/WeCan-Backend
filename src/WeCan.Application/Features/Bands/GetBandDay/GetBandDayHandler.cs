using WeCan.Application.Features.Bands.Readings;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Bands;
using WeCan.Domain.Features.Plans;

namespace WeCan.Application.Features.Bands.GetBandDay;

/// <summary>Shows what the caller's band brought on one day.</summary>
public sealed class GetBandDayHandler(ICurrentCaller caller, IBandReadingStore store)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="query">The day.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public async Task<Outcome<DayReadings>> HandleAsync(GetBandDayQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return new Outcome<DayReadings>.Refused(new Refusal.Forbidden());
        }

        if (BandDay.ParseDate(query.Date) is not { } date)
        {
            return new Outcome<DayReadings>.Refused(new Refusal.Invalid("date"));
        }

        if (!TimeZoneNames.IsKnown(query.TimeZone))
        {
            return new Outcome<DayReadings>.Refused(new Refusal.Invalid("timeZone"));
        }

        var day = BandDay.Of(date, TimeZoneInfo.FindSystemTimeZoneById(query.TimeZone!));
        return await store.ReadAsync(account.UserId, day, cancellationToken) is { } readings
            ? new Outcome<DayReadings>.Done(readings)
            : new Outcome<DayReadings>.Refused(new Refusal.NotEligible());
    }
}
