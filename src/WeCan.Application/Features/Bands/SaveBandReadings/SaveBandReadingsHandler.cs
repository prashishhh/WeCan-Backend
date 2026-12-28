using WeCan.Application.Features.Bands.Readings;
using WeCan.Application.Features.Users.GetCurrentUser;
using WeCan.Application.Outcomes;
using WeCan.Domain.Features.Bands;

namespace WeCan.Application.Features.Bands.SaveBandReadings;

/// <summary>Saves what the app copied from the caller's band.</summary>
public sealed class SaveBandReadingsHandler(ICurrentCaller caller, IBandReadingStore store, TimeProvider clock)
{
    /// <summary>Runs the operation for the current caller.</summary>
    /// <param name="command">The readings.</param>
    /// <param name="cancellationToken">Cancels the operation before it commits.</param>
    public async Task<Outcome<SavedReadings>> HandleAsync(SaveBandReadingsCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        if (caller.GetIdentity() is not CallerIdentity.Account account)
        {
            return Refused(new Refusal.Forbidden());
        }

        if (command.ConnectionId is not { } connectionId || connectionId == Guid.Empty)
        {
            return Refused(new Refusal.Invalid("connectionId"));
        }

        if (Read(command.Steps, Steps) is not { } steps)
        {
            return Refused(new Refusal.Invalid("steps"));
        }

        if (Read(command.HeartRates, Rate) is not { } heartRates)
        {
            return Refused(new Refusal.Invalid("heartRates"));
        }

        return await store.SaveAsync(account.UserId, new CopiedReadings(connectionId, steps, heartRates),
            clock.GetUtcNow(), cancellationToken);
    }

    private static Outcome<SavedReadings>.Refused Refused(Refusal reason) => new(reason);

    // A reading without its time or value is a mistake of the app, unlike a value that a band made up.
    private static List<TRead>? Read<TSent, TRead>(IReadOnlyList<TSent?>? sent, Func<TSent, TRead?> read)
        where TSent : class where TRead : class
    {
        if (sent is { Count: > BandReadings.MostInOneRequest })
        {
            return null;
        }

        var readings = new List<TRead>(sent?.Count ?? 0);
        foreach (var item in sent ?? [])
        {
            if (item is null || read(item) is not { } reading)
            {
                return null;
            }

            readings.Add(reading);
        }

        return readings;
    }

    private static StepSlot? Steps(SentSteps sent) =>
        BandReadings.ParseTime(sent.StartsAt) is { } startsAt && sent.Steps is { } steps
            ? new StepSlot(startsAt, steps, sent.DistanceMeters, sent.Calories) : null;

    private static HeartRate? Rate(SentHeartRate sent) =>
        BandReadings.ParseTime(sent.MeasuredAt) is { } measuredAt && sent.BeatsPerMinute is { } beats
            ? new HeartRate(measuredAt, beats) : null;
}
